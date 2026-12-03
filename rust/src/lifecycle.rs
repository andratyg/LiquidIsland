use std::ffi::OsStr;
use std::io;
use std::os::windows::ffi::OsStrExt;
use std::os::windows::process::CommandExt;
use std::path::{Path, PathBuf};
use std::process::Command;
use std::time::Duration;

use windows::core::{BOOL, PCWSTR};
use windows::Win32::Foundation::{
    CloseHandle, GetLastError, ERROR_ALREADY_EXISTS, HANDLE, HWND, LPARAM, WAIT_ABANDONED, WAIT_OBJECT_0, WPARAM,
};
use windows::Win32::System::Threading::{
    CreateMutexW, OpenProcess, ReleaseMutex, WaitForSingleObject, PROCESS_SYNCHRONIZE,
};
use windows::Win32::UI::WindowsAndMessaging::{
    EnumWindows, GetWindowLongW, GetWindowTextW, GetWindowThreadProcessId, PostMessageW, GWL_STYLE, WM_CLOSE,
    WS_CAPTION, WS_CHILD, WS_POPUP,
};

pub const MUTEX_BASE: &str = r"Local\TygIsland";
// Hybrid: one Rust companion per C# Tyg (same TYG_DIR suffix rule)
pub const COMPANION_MUTEX_BASE: &str = r"Local\TygCompanion";
// Same title as the C# Island form and the Rust IslandStub
pub const ISLAND_TITLE: &str = "Tyg";
// Program.cs: old copy gets 15 s to quit, then 20 s for the mutex
pub const AFTER_EXIT_WAIT: Duration = Duration::from_secs(15);
pub const MUTEX_WAIT: Duration = Duration::from_secs(20);

pub fn dry_mode() -> bool {
    std::env::var("TYG_DOCK_DRY").map(|v| v == "1").unwrap_or(false)
}

pub fn test_dir_from_env() -> Option<PathBuf> {
    std::env::var_os("TYG_DIR").filter(|v| !v.is_empty()).map(PathBuf::from)
}

#[derive(Debug, Default, Clone, PartialEq, Eq)]
pub struct CliArgs {
    pub restore: bool,
    pub takeover: bool,
    pub after_pid: Option<u32>,
    pub smoke_dry: bool,
    pub companion: bool,
    pub parent_pid: Option<u32>,
}

pub fn parse_args<I, S>(args: I) -> CliArgs
where
    I: IntoIterator<Item = S>,
    S: AsRef<str>,
{
    let mut out = CliArgs::default();
    let mut it = args.into_iter();
    while let Some(a) = it.next() {
        match a.as_ref() {
            "--restore" => out.restore = true,
            "--takeover" => out.takeover = true,
            "--smoke-dry" => out.smoke_dry = true,
            "--after" => out.after_pid = it.next().and_then(|p| p.as_ref().parse().ok()),
            "--companion" => out.companion = true,
            "--parent" => out.parent_pid = it.next().and_then(|p| p.as_ref().parse().ok()),
            _ => {}
        }
    }
    out
}

// .NET Framework x64 String.GetHashCode (non-randomized), over UTF-16 units
pub fn dotnet_string_hash(s: &str) -> i32 {
    let units: Vec<u16> = s.encode_utf16().collect();
    let mut h1: i32 = 5381;
    let mut h2: i32 = 5381;
    let mut i = 0;
    while i < units.len() {
        let c = units[i] as i32;
        if c == 0 {
            break;
        }
        h1 = (h1 << 5).wrapping_add(h1) ^ c;
        let Some(&c2) = units.get(i + 1) else { break };
        if c2 == 0 {
            break;
        }
        h2 = (h2 << 5).wrapping_add(h2) ^ c2 as i32;
        i += 2;
    }
    h1.wrapping_add(h2.wrapping_mul(1_566_083_941))
}

// String.ToLowerInvariant maps one UTF-16 unit to one
fn to_lower_invariant(s: &str) -> String {
    s.chars()
        .map(|c| {
            let mut low = c.to_lowercase();
            match (low.next(), low.next()) {
                (Some(l), None) if (l as u32) < 0x1_0000 || (c as u32) >= 0x1_0000 => l,
                _ => c,
            }
        })
        .collect()
}

// Base.cs Settings.MutexName: test copies get a per-dir mutex so they run beside the real one
pub fn mutex_name(test_dir: Option<&Path>) -> String {
    mutex_name_for(MUTEX_BASE, test_dir)
}

pub fn mutex_name_for(base: &str, test_dir: Option<&Path>) -> String {
    let Some(dir) = test_dir else { return base.to_string() };
    let full = std::path::absolute(dir).unwrap_or_else(|_| dir.to_path_buf());
    let lowered = to_lower_invariant(&full.to_string_lossy());
    format!("{base}-{}", dotnet_string_hash(&lowered) & 0x7fff_ffff)
}

pub struct NamedMutex {
    handle: HANDLE,
}

impl Drop for NamedMutex {
    fn drop(&mut self) {
        unsafe {
            let _ = ReleaseMutex(self.handle);
            let _ = CloseHandle(self.handle);
        }
    }
}

// Owner only; a second companion for the same Tyg gets None and quits
pub fn acquire_named(name: &str) -> Option<NamedMutex> {
    let name_w = wide(name);
    let handle = unsafe { CreateMutexW(None, true, PCWSTR(name_w.as_ptr())) }.ok()?;
    if unsafe { GetLastError() } == ERROR_ALREADY_EXISTS {
        unsafe {
            let _ = CloseHandle(handle);
        }
        return None;
    }
    Some(NamedMutex { handle })
}

// Only the C# Island (or IslandStub) accepts an outside WM_CLOSE and gives the taskbar back.
// "Tyg Dock" and "Bar atas" refuse it; a "Tyg" MessageBox has a caption and is left alone.
pub fn is_takeover_target_window(title: &str, style: u32, is_popup: bool) -> bool {
    is_popup
        && title == ISLAND_TITLE
        && style & WS_POPUP.0 != 0
        && style & (WS_CAPTION.0 | WS_CHILD.0) == 0
}

pub struct InstanceGuard {
    handle: HANDLE,
    name: String,
}

impl InstanceGuard {
    pub fn name(&self) -> &str {
        &self.name
    }
}

impl Drop for InstanceGuard {
    fn drop(&mut self) {
        unsafe {
            let _ = ReleaseMutex(self.handle);
            let _ = CloseHandle(self.handle);
        }
    }
}

fn wide(s: &str) -> Vec<u16> {
    OsStr::new(s).encode_wide().chain(Some(0)).collect()
}

fn wait_mutex(handle: HANDLE, timeout: Duration) -> bool {
    let r = unsafe { WaitForSingleObject(handle, timeout.as_millis() as u32) };
    // Abandoned: the old copy died holding it, which still hands it over
    r == WAIT_OBJECT_0 || r == WAIT_ABANDONED
}

pub fn wait_for_pid_exit(pid: u32, timeout: Duration) {
    let Ok(h) = (unsafe { OpenProcess(PROCESS_SYNCHRONIZE, false, pid) }) else { return };
    unsafe {
        let _ = WaitForSingleObject(h, timeout.as_millis() as u32);
        let _ = CloseHandle(h);
    }
}

unsafe extern "system" fn collect_targets(hwnd: HWND, lparam: LPARAM) -> BOOL {
    let found = &mut *(lparam.0 as *mut Vec<isize>);
    let mut pid = 0u32;
    GetWindowThreadProcessId(hwnd, Some(&mut pid));
    if pid == std::process::id() {
        return true.into();
    }
    let mut buf = [0u16; 16];
    let n = GetWindowTextW(hwnd, &mut buf);
    let title = String::from_utf16_lossy(&buf[..n.max(0) as usize]);
    let style = GetWindowLongW(hwnd, GWL_STYLE) as u32;
    if is_takeover_target_window(&title, style, style & WS_POPUP.0 != 0) {
        found.push(hwnd.0 as isize);
    }
    true.into()
}

// Asks every other running Island to close; returns how many were asked
pub fn close_takeover_targets() -> usize {
    let mut found: Vec<isize> = Vec::new();
    unsafe {
        let _ = EnumWindows(Some(collect_targets), LPARAM(&mut found as *mut Vec<isize> as isize));
        for &h in &found {
            let _ = PostMessageW(Some(HWND(h as *mut _)), WM_CLOSE, WPARAM(0), LPARAM(0));
        }
    }
    found.len()
}

// Program.cs RunIsland: --after waits for the old pid, then owner or waiter on the mutex
pub fn acquire_instance(takeover: bool, after_pid: Option<u32>, test_dir: Option<&Path>) -> Option<InstanceGuard> {
    if let Some(pid) = after_pid {
        wait_for_pid_exit(pid, AFTER_EXIT_WAIT);
    }
    let name = mutex_name(test_dir);
    let name_w = wide(&name);
    let handle = unsafe { CreateMutexW(None, true, PCWSTR(name_w.as_ptr())) }.ok()?;
    let existed = unsafe { GetLastError() } == ERROR_ALREADY_EXISTS;
    if !existed {
        return Some(InstanceGuard { handle, name });
    }
    if takeover {
        close_takeover_targets();
    }
    if (takeover || after_pid.is_some()) && wait_mutex(handle, MUTEX_WAIT) {
        return Some(InstanceGuard { handle, name });
    }
    unsafe {
        let _ = CloseHandle(handle);
    }
    None
}

// tyg-rs.exe sits beside Tyg.exe when shipped, or in rust\target\<profile>\ during development
pub fn find_csharp_exe(exe_dir: &Path) -> Option<PathBuf> {
    exe_dir
        .ancestors()
        .take(4)
        .map(|d| d.join("Tyg.exe"))
        .find(|p| p.is_file())
}

pub fn spawn_csharp_tyg() -> io::Result<()> {
    const DETACHED_PROCESS: u32 = 0x0000_0008;
    let me = std::env::current_exe()?;
    let dir = me.parent().unwrap_or(Path::new("."));
    let exe = find_csharp_exe(dir).ok_or_else(|| io::Error::new(io::ErrorKind::NotFound, "Tyg.exe"))?;
    Command::new(&exe)
        .arg("--after")
        .arg(std::process::id().to_string())
        .current_dir(exe.parent().unwrap_or(dir))
        .creation_flags(DETACHED_PROCESS)
        .spawn()
        .map(|_| ())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn takeover_matches_only_main_island_window_not_dock_or_topbar() {
        assert!(is_takeover_target_window("Tyg", 0x8000_0000, true));
        assert!(!is_takeover_target_window("Tyg Dock", 0x8000_0000, true));
        assert!(!is_takeover_target_window("Bar atas", 0x8000_0000, true));
        assert!(!is_takeover_target_window("Top bar", 0x8000_0000, true));
        assert!(!is_takeover_target_window("Tyg", 0x00CF_0000, false));
        // MessageBox "Tyg" from --restore: WS_POPUP | WS_CAPTION | WS_SYSMENU
        assert!(!is_takeover_target_window("Tyg", 0x80C8_0000, true));
    }

    #[test]
    fn dotnet_hash_matches_framework_x64_vectors() {
        // From Windows PowerShell 5.1 (.NET 4.x, 64-bit): ("s".GetHashCode() -band 0x7fffffff)
        let cases = [
            ("", 371_857_150),
            ("a", 372_029_373),
            ("ab", 1_093_630_535),
            ("abc", 1_099_313_834),
            (r"c:\temp\tyg test", 2_026_047_509),
            (r"d:\tyg-data\isolated\", 1_757_052_642),
            ("c:\\users\\\u{e9}\\tyg", 384_607_040),
        ];
        for (s, want) in cases {
            assert_eq!(dotnet_string_hash(s) & 0x7fff_ffff, want, "hash of {s:?}");
        }
    }

    #[test]
    fn mutex_name_isolates_test_dirs_case_insensitively() {
        assert_eq!(mutex_name(None), r"Local\TygIsland");
        assert_eq!(mutex_name(Some(Path::new(r"C:\Temp\Tyg Test"))), r"Local\TygIsland-2026047509");
        assert_eq!(mutex_name(Some(Path::new(r"c:\temp\tyg test"))), r"Local\TygIsland-2026047509");
        assert_ne!(mutex_name(Some(Path::new(r"C:\Temp\Other"))), mutex_name(Some(Path::new(r"C:\Temp\Tyg Test"))));
    }

    #[test]
    fn parses_cli_flags() {
        assert_eq!(parse_args(["--after", "4242"]).after_pid, Some(4242));
        assert_eq!(parse_args(["--after", "x"]).after_pid, None);
        let a = parse_args(["--takeover", "--smoke-dry"]);
        assert!(a.takeover && a.smoke_dry && !a.restore);
        assert!(parse_args(["--restore"]).restore);
        let c = parse_args(["--companion", "--parent", "777"]);
        assert!(c.companion && !c.restore);
        assert_eq!(c.parent_pid, Some(777));
        assert_eq!(parse_args(["--companion"]).parent_pid, None);
    }

    #[test]
    fn companion_mutex_follows_the_island_suffix_rule() {
        let dir = std::env::temp_dir().join("tyg_rs_companion_name");
        let island = mutex_name(Some(&dir));
        let comp = mutex_name_for(COMPANION_MUTEX_BASE, Some(&dir));
        assert_eq!(island.rsplit('-').next(), comp.rsplit('-').next(), "same hash suffix as the C# island");
        assert_eq!(mutex_name_for(COMPANION_MUTEX_BASE, None), r"Local\TygCompanion");
    }

    #[test]
    fn second_instance_is_refused_until_owner_releases() {
        let dir = std::env::temp_dir().join(format!("tyg_rs_t2_mutex_{}", std::process::id()));
        let first = acquire_instance(false, None, Some(&dir)).expect("first owns the mutex");
        assert!(first.name().starts_with(r"Local\TygIsland-"));
        // Separate thread: a mutex is re-entrant for its owning thread
        let d2 = dir.clone();
        let refused = std::thread::spawn(move || acquire_instance(false, None, Some(&d2)).is_none()).join().unwrap();
        assert!(refused, "plain second start must exit");
        drop(first);
        let d3 = dir.clone();
        let reacquired = std::thread::spawn(move || acquire_instance(false, None, Some(&d3)).is_some()).join().unwrap();
        assert!(reacquired);
    }

    #[test]
    fn finds_csharp_exe_beside_or_above_target_dir() {
        let root = std::env::temp_dir().join(format!("tyg_rs_t2_exe_{}", std::process::id()));
        let release = root.join("rust").join("target").join("release");
        std::fs::create_dir_all(&release).unwrap();
        assert!(find_csharp_exe(&release).is_none());
        std::fs::write(root.join("Tyg.exe"), b"MZ").unwrap();
        assert_eq!(find_csharp_exe(&release), Some(root.join("Tyg.exe")));
        std::fs::write(release.join("Tyg.exe"), b"MZ").unwrap();
        assert_eq!(find_csharp_exe(&release), Some(release.join("Tyg.exe")), "sibling wins");
        let _ = std::fs::remove_dir_all(&root);
    }
}
