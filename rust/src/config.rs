use std::cmp::Ordering;
use std::ffi::{c_void, OsStr};
use std::fs::OpenOptions;
use std::io::{self, Read};
use std::os::windows::ffi::OsStrExt;
use std::os::windows::fs::OpenOptionsExt;
use std::path::{Path, PathBuf};
use std::sync::Mutex;
use std::thread::{self, JoinHandle};
use std::time::Duration;

use windows::core::PCWSTR;
use windows::Win32::Foundation::{CloseHandle, LocalFree, HANDLE, HLOCAL, WAIT_OBJECT_0};
use windows::Win32::Security::Cryptography::{
    CryptProtectData, CryptUnprotectData, CRYPTPROTECT_UI_FORBIDDEN, CRYPT_INTEGER_BLOB,
};
use windows::Win32::Storage::FileSystem::{
    CreateFileW, MoveFileExW, ReadDirectoryChangesW, FILE_ACTION_ADDED, FILE_ACTION_MODIFIED,
    FILE_ACTION_RENAMED_NEW_NAME, FILE_FLAG_BACKUP_SEMANTICS, FILE_FLAG_OVERLAPPED,
    FILE_LIST_DIRECTORY, FILE_NOTIFY_CHANGE_FILE_NAME, FILE_NOTIFY_CHANGE_LAST_WRITE,
    FILE_NOTIFY_CHANGE_SIZE, FILE_NOTIFY_INFORMATION, FILE_SHARE_DELETE, FILE_SHARE_READ,
    FILE_SHARE_WRITE, MOVEFILE_REPLACE_EXISTING, OPEN_EXISTING,
};
use windows::Win32::System::IO::{CancelIoEx, GetOverlappedResult, OVERLAPPED};
use windows::Win32::System::Threading::{
    CreateEventW, ResetEvent, SetEvent, WaitForMultipleObjects, INFINITE,
};

const DESK_KEYS: [&str; 4] = ["dockbar.on", "dockbar.replace", "place", "dock"];
const NO_VALUE: &str = "\u{0001}";
const SHARE_ALL: u32 = FILE_SHARE_READ.0 | FILE_SHARE_WRITE.0 | FILE_SHARE_DELETE.0;

type DiskSig = (u64, u64);

pub struct SettingsStore {
    dir: PathBuf,
    file_path: PathBuf,
    fresh: bool,
    entries: Vec<(String, String)>,
    last_disk_sig: Mutex<Option<DiskSig>>,
}

impl SettingsStore {
    pub fn default_dir() -> PathBuf {
        if let Some(dir) = std::env::var_os("TYG_DIR").filter(|v| !v.is_empty()) {
            let p = PathBuf::from(dir);
            return std::path::absolute(&p).unwrap_or(p);
        }
        if let Some(appdata) = std::env::var_os("APPDATA").filter(|v| !v.is_empty()) {
            return PathBuf::from(appdata).join("Tyg");
        }
        std::env::temp_dir().join("Tyg")
    }

    pub fn load() -> Self {
        Self::load_from(&Self::default_dir())
    }

    pub fn load_from(dir: &Path) -> Self {
        let dir_buf = dir.to_path_buf();
        let file_path = dir_buf.join("settings.ini");
        let loaded = read_entries(&file_path);
        Self {
            dir: dir_buf,
            file_path,
            fresh: loaded.fresh,
            entries: loaded.entries,
            last_disk_sig: Mutex::new(loaded.sig),
        }
    }

    pub fn reload(&mut self) {
        let loaded = read_entries(&self.file_path);
        self.entries = loaded.entries;
        *self.last_disk_sig.lock().unwrap() = loaded.sig;
    }

    pub fn dir(&self) -> &Path {
        &self.dir
    }

    pub fn file_path(&self) -> &Path {
        &self.file_path
    }

    pub fn is_fresh(&self) -> bool {
        self.fresh
    }

    pub fn keys(&self) -> Vec<String> {
        self.entries.iter().map(|(k, _)| k.clone()).collect()
    }

    pub fn get(&self, key: &str, fallback: &str) -> String {
        self.find(key).unwrap_or(fallback).to_string()
    }

    pub fn get_bool(&self, key: &str, fallback: bool) -> bool {
        let Some(v) = self.find(key) else {
            return fallback;
        };
        if v.eq_ignore_ascii_case("1") || v.eq_ignore_ascii_case("true") {
            true
        } else if v.eq_ignore_ascii_case("0") || v.eq_ignore_ascii_case("false") {
            false
        } else {
            fallback
        }
    }

    pub fn get_int(&self, key: &str, fallback: i32) -> i32 {
        self.find(key)
            .and_then(|v| v.trim().parse::<i32>().ok())
            .unwrap_or(fallback)
    }

    pub fn has(&self, key: &str) -> bool {
        self.find(key).is_some_and(|v| !v.is_empty())
    }

    pub fn set_str(&mut self, key: &str, val: &str) {
        upsert_sorted(&mut self.entries, key, val);
    }

    pub fn set_bool(&mut self, key: &str, val: bool) {
        self.set_str(key, if val { "1" } else { "0" });
    }

    pub fn set_int(&mut self, key: &str, val: i32) {
        self.set_str(key, &val.to_string());
    }

    pub fn remove(&mut self, key: &str) {
        if let Ok(idx) = self.entries.binary_search_by(|(k, _)| cmp_ignore_case(k, key)) {
            self.entries.remove(idx);
        }
    }

    pub fn save(&self) -> io::Result<()> {
        std::fs::create_dir_all(&self.dir)?;
        let mut text = String::new();
        for (k, v) in &self.entries {
            text.push_str(k);
            text.push('=');
            text.push_str(v);
            text.push_str("\r\n");
        }
        let bytes = text.into_bytes();
        let new_sig = Some((bytes.len() as u64, fnv1a64(&bytes)));
        // Record signature before swapping so a concurrent watcher ignores our own write.
        let prev_sig = {
            let mut guard = self.last_disk_sig.lock().unwrap();
            let prev = *guard;
            *guard = new_sig;
            prev
        };
        if let Err(err) = atomic_write(&self.file_path, &bytes) {
            *self.last_disk_sig.lock().unwrap() = prev_sig;
            return Err(err);
        }
        Ok(())
    }

    pub fn set_desk_mode(&mut self, bar: bool) {
        let top_bar_on = self.get("desk", "biasa") == "bar";
        if bar == top_bar_on {
            return;
        }
        if bar {
            let mut prev = String::new();
            for k in DESK_KEYS {
                let val = if self.has(k) {
                    self.get(k, "")
                } else {
                    NO_VALUE.to_string()
                };
                prev.push_str(k);
                prev.push('=');
                prev.push_str(&val);
                prev.push('\n');
            }
            self.set_str("desk.prev", &base64_encode(prev.as_bytes()));
            self.set_bool("dockbar.on", true);
            self.set_bool("dockbar.replace", true);
            self.set_str("place", "top");
            self.set_bool("dock", true);
            self.set_str("desk", "bar");
        } else {
            let encoded = self.get("desk.prev", "");
            if let Some(decoded) = base64_decode(&encoded) {
                if let Ok(saved) = String::from_utf8(decoded) {
                    for line in saved.split('\n') {
                        let Some((k, v)) = line.split_once('=') else {
                            continue;
                        };
                        if k.is_empty() || !DESK_KEYS.contains(&k) {
                            continue;
                        }
                        if v == NO_VALUE {
                            self.remove(k);
                        } else {
                            self.set_str(k, v);
                        }
                    }
                }
            }
            self.remove("desk.prev");
            self.set_str("desk", "biasa");
        }
    }

    pub fn should_reload_on_fs_event(&self) -> bool {
        let current_sig = match read_shared(&self.file_path) {
            Ok(bytes) => Some((bytes.len() as u64, fnv1a64(&bytes))),
            Err(e) if e.kind() == io::ErrorKind::NotFound => None,
            Err(_) => return false,
        };
        current_sig != *self.last_disk_sig.lock().unwrap()
    }

    fn find(&self, key: &str) -> Option<&str> {
        self.entries
            .binary_search_by(|(k, _)| cmp_ignore_case(k, key))
            .ok()
            .map(|idx| self.entries[idx].1.as_str())
    }
}

pub struct SettingsWatcher {
    stop_event: isize,
    worker: Option<JoinHandle<()>>,
}

impl SettingsWatcher {
    pub fn start<F>(dir: &Path, mut on_change: F) -> io::Result<Self>
    where
        F: FnMut() + Send + 'static,
    {
        std::fs::create_dir_all(dir)?;
        let dir_w = wide_null(dir.as_os_str());
        let dir_raw = unsafe {
            CreateFileW(
                PCWSTR(dir_w.as_ptr()),
                FILE_LIST_DIRECTORY.0,
                FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                None,
                OPEN_EXISTING,
                FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OVERLAPPED,
                None,
            )
            .map_err(win_err_to_io)?
        }
        .0 as isize;

        let io_raw = match unsafe { CreateEventW(None, true, false, PCWSTR::null()) } {
            Ok(h) => h.0 as isize,
            Err(e) => {
                unsafe {
                    let _ = CloseHandle(HANDLE(dir_raw as *mut c_void));
                }
                return Err(win_err_to_io(e));
            }
        };

        let stop_raw = match unsafe { CreateEventW(None, true, false, PCWSTR::null()) } {
            Ok(h) => h.0 as isize,
            Err(e) => {
                unsafe {
                    let _ = CloseHandle(HANDLE(io_raw as *mut c_void));
                    let _ = CloseHandle(HANDLE(dir_raw as *mut c_void));
                }
                return Err(win_err_to_io(e));
            }
        };

        let worker = thread::Builder::new()
            .name("tyg-settings-watch".into())
            .spawn(move || {
                watch_loop(dir_raw, io_raw, stop_raw, &mut on_change);
            })?;

        Ok(Self {
            stop_event: stop_raw,
            worker: Some(worker),
        })
    }
}

impl Drop for SettingsWatcher {
    fn drop(&mut self) {
        unsafe {
            let _ = SetEvent(HANDLE(self.stop_event as *mut c_void));
        }
        if let Some(worker) = self.worker.take() {
            let _ = worker.join();
        }
        unsafe {
            let _ = CloseHandle(HANDLE(self.stop_event as *mut c_void));
        }
    }
}

#[repr(align(4))]
struct AlignedNotifyBuf([u8; 4096]);

fn watch_loop(dir_raw: isize, io_raw: isize, stop_raw: isize, on_change: &mut dyn FnMut()) {
    let dir_h = HANDLE(dir_raw as *mut c_void);
    let io_h = HANDLE(io_raw as *mut c_void);
    let stop_h = HANDLE(stop_raw as *mut c_void);
    let filter =
        FILE_NOTIFY_CHANGE_FILE_NAME | FILE_NOTIFY_CHANGE_LAST_WRITE | FILE_NOTIFY_CHANGE_SIZE;
    let mut buf = AlignedNotifyBuf([0u8; 4096]);

    loop {
        unsafe {
            let _ = ResetEvent(io_h);
        }
        let mut overlapped = OVERLAPPED {
            hEvent: io_h,
            ..Default::default()
        };

        let issued = unsafe {
            ReadDirectoryChangesW(
                dir_h,
                buf.0.as_mut_ptr().cast(),
                buf.0.len() as u32,
                false,
                filter,
                None,
                Some(&mut overlapped),
                None,
            )
        };
        if issued.is_err() {
            break;
        }

        let handles = [io_h, stop_h];
        let wait = unsafe { WaitForMultipleObjects(&handles, false, INFINITE) };
        if wait != WAIT_OBJECT_0 {
            // Drain kernel I/O before the stack OVERLAPPED and buffer drop.
            unsafe {
                let _ = CancelIoEx(dir_h, Some(&overlapped));
                let mut ignored = 0u32;
                let _ = GetOverlappedResult(dir_h, &overlapped, &mut ignored, true);
            }
            break;
        }

        let mut transferred = 0u32;
        let ok = unsafe { GetOverlappedResult(dir_h, &overlapped, &mut transferred, false) };
        if ok.is_err() {
            break;
        }

        if transferred == 0 || notify_mentions_settings(&buf.0[..transferred as usize]) {
            on_change();
        }
    }

    unsafe {
        let _ = CloseHandle(io_h);
        let _ = CloseHandle(dir_h);
    }
}

fn notify_mentions_settings(bytes: &[u8]) -> bool {
    let hdr_size = std::mem::offset_of!(FILE_NOTIFY_INFORMATION, FileName);
    let mut offset = 0usize;
    while offset + hdr_size <= bytes.len() {
        let info = unsafe { &*(bytes.as_ptr().add(offset) as *const FILE_NOTIFY_INFORMATION) };
        let name_bytes = info.FileNameLength as usize;
        let name_start = offset + hdr_size;
        if name_start + name_bytes <= bytes.len() {
            let wide_len = name_bytes / 2;
            let wide =
                unsafe { std::slice::from_raw_parts(info.FileName.as_ptr(), wide_len) };
            let relevant_action = info.Action == FILE_ACTION_ADDED
                || info.Action == FILE_ACTION_MODIFIED
                || info.Action == FILE_ACTION_RENAMED_NEW_NAME;
            if relevant_action && wide_eq_settings_ini(wide) {
                return true;
            }
        }
        if info.NextEntryOffset == 0 {
            break;
        }
        offset = offset.saturating_add(info.NextEntryOffset as usize);
    }
    false
}

fn wide_eq_settings_ini(wide: &[u16]) -> bool {
    const TARGET: &[u8; 12] = b"settings.ini";
    if wide.len() != TARGET.len() {
        return false;
    }
    wide.iter()
        .zip(TARGET.iter())
        .all(|(&w, &t)| w < 128 && (w as u8).to_ascii_lowercase() == t)
}

pub fn dpapi_protect(plain: &[u8]) -> io::Result<Vec<u8>> {
    let mut empty = 0u8;
    let in_ptr = if plain.is_empty() {
        &mut empty as *mut u8
    } else {
        plain.as_ptr() as *mut u8
    };
    let in_blob = CRYPT_INTEGER_BLOB {
        cbData: u32::try_from(plain.len())
            .map_err(|_| io::Error::new(io::ErrorKind::InvalidInput, "input too large"))?,
        pbData: in_ptr,
    };
    let mut out_blob = CRYPT_INTEGER_BLOB::default();
    unsafe {
        CryptProtectData(
            &in_blob,
            PCWSTR::null(),
            None,
            None,
            None,
            CRYPTPROTECT_UI_FORBIDDEN,
            &mut out_blob,
        )
        .map_err(win_err_to_io)?;
        let out = copy_and_free_blob(&out_blob);
        Ok(out)
    }
}

pub fn dpapi_unprotect(cipher: &[u8]) -> io::Result<Vec<u8>> {
    let mut empty = 0u8;
    let in_ptr = if cipher.is_empty() {
        &mut empty as *mut u8
    } else {
        cipher.as_ptr() as *mut u8
    };
    let in_blob = CRYPT_INTEGER_BLOB {
        cbData: u32::try_from(cipher.len())
            .map_err(|_| io::Error::new(io::ErrorKind::InvalidInput, "input too large"))?,
        pbData: in_ptr,
    };
    let mut out_blob = CRYPT_INTEGER_BLOB::default();
    unsafe {
        CryptUnprotectData(
            &in_blob,
            None,
            None,
            None,
            None,
            CRYPTPROTECT_UI_FORBIDDEN,
            &mut out_blob,
        )
        .map_err(win_err_to_io)?;
        let out = copy_and_free_blob(&out_blob);
        Ok(out)
    }
}

unsafe fn copy_and_free_blob(blob: &CRYPT_INTEGER_BLOB) -> Vec<u8> {
    let out = if blob.cbData == 0 || blob.pbData.is_null() {
        Vec::new()
    } else {
        std::slice::from_raw_parts(blob.pbData, blob.cbData as usize).to_vec()
    };
    if !blob.pbData.is_null() {
        let _ = LocalFree(Some(HLOCAL(blob.pbData.cast())));
    }
    out
}

struct LoadedSettings {
    fresh: bool,
    entries: Vec<(String, String)>,
    sig: Option<DiskSig>,
}

fn read_entries(path: &Path) -> LoadedSettings {
    match read_shared(path) {
        Ok(bytes) => {
            let sig = Some((bytes.len() as u64, fnv1a64(&bytes)));
            let text = String::from_utf8_lossy(&bytes);
            let mut entries = Vec::new();
            for raw in text.lines() {
                if let Some((k, v)) = parse_line(raw) {
                    upsert_sorted(&mut entries, k, v);
                }
            }
            LoadedSettings {
                fresh: false,
                entries,
                sig,
            }
        }
        Err(e) if e.kind() == io::ErrorKind::NotFound => LoadedSettings {
            fresh: true,
            entries: Vec::new(),
            sig: None,
        },
        Err(_) => LoadedSettings {
            fresh: !path.exists(),
            entries: Vec::new(),
            sig: None,
        },
    }
}

fn read_shared(path: &Path) -> io::Result<Vec<u8>> {
    let mut f = OpenOptions::new()
        .read(true)
        .share_mode(SHARE_ALL)
        .open(path)?;
    let mut buf = Vec::new();
    f.read_to_end(&mut buf)?;
    Ok(buf)
}

pub fn parse_line(raw: &str) -> Option<(&str, &str)> {
    // Strip UTF-8 BOM explicitly because str::trim does not remove U+FEFF.
    let line = raw
        .trim_start_matches('\u{feff}')
        .trim()
        .trim_start_matches('\u{feff}')
        .trim_start();
    if line.is_empty() || line.starts_with('#') {
        return None;
    }
    let (k, v) = line.split_once('=')?;
    let key = k.trim();
    if key.is_empty() {
        return None;
    }
    Some((key, v.trim()))
}

fn upsert_sorted(entries: &mut Vec<(String, String)>, key: &str, val: &str) {
    match entries.binary_search_by(|(k, _)| cmp_ignore_case(k, key)) {
        Ok(idx) => entries[idx].1 = val.to_string(),
        Err(idx) => entries.insert(idx, (key.to_string(), val.to_string())),
    }
}

// .NET StringComparer.OrdinalIgnoreCase: each UTF-16 unit upper-cased, then compared.
// Upper, not lower, decides where '_' and '[' land relative to letters.
fn upper_unit(u: u16) -> u16 {
    let Some(c) = char::from_u32(u as u32) else { return u };
    let mut up = c.to_uppercase();
    match (up.next(), up.next()) {
        (Some(x), None) if (x as u32) < 0x1_0000 => x as u16,
        _ => u,
    }
}

fn cmp_ignore_case(a: &str, b: &str) -> Ordering {
    a.encode_utf16().map(upper_unit).cmp(b.encode_utf16().map(upper_unit))
}

fn atomic_write(path: &Path, bytes: &[u8]) -> io::Result<()> {
    let mut tmp_os = path.as_os_str().to_os_string();
    tmp_os.push(".tmp");
    let tmp_path = PathBuf::from(tmp_os);
    std::fs::write(&tmp_path, bytes)?;

    let tmp_w = wide_null(tmp_path.as_os_str());
    let dst_w = wide_null(path.as_os_str());
    let mut last_err = None;
    for attempt in 0..3 {
        let res = unsafe {
            MoveFileExW(
                PCWSTR(tmp_w.as_ptr()),
                PCWSTR(dst_w.as_ptr()),
                MOVEFILE_REPLACE_EXISTING,
            )
        };
        match res {
            Ok(()) => return Ok(()),
            Err(e) => {
                last_err = Some(win_err_to_io(e));
                if attempt < 2 {
                    thread::sleep(Duration::from_millis(15));
                }
            }
        }
    }

    if std::fs::copy(&tmp_path, path).is_ok() {
        let _ = std::fs::remove_file(&tmp_path);
        return Ok(());
    }
    let _ = std::fs::remove_file(&tmp_path);
    Err(last_err.unwrap_or_else(|| io::Error::other("MoveFileExW failed")))
}

fn wide_null(s: &OsStr) -> Vec<u16> {
    s.encode_wide().chain(std::iter::once(0)).collect()
}

fn win_err_to_io(err: windows::core::Error) -> io::Error {
    let code = err.code().0;
    if (code as u32 & 0xFFFF_0000) == 0x8007_0000 {
        io::Error::from_raw_os_error(code & 0xFFFF)
    } else {
        io::Error::other(err.to_string())
    }
}

fn fnv1a64(bytes: &[u8]) -> u64 {
    let mut hash: u64 = 0xcbf29ce484222325;
    for &b in bytes {
        hash ^= u64::from(b);
        hash = hash.wrapping_mul(0x100000001b3);
    }
    hash
}

fn base64_encode(data: &[u8]) -> String {
    const TABLE: &[u8; 64] =
        b"ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    let mut out = String::with_capacity(data.len().div_ceil(3) * 4);
    for chunk in data.chunks(3) {
        let b0 = u32::from(chunk[0]);
        let b1 = if chunk.len() > 1 { u32::from(chunk[1]) } else { 0 };
        let b2 = if chunk.len() > 2 { u32::from(chunk[2]) } else { 0 };
        let triple = (b0 << 16) | (b1 << 8) | b2;
        out.push(TABLE[((triple >> 18) & 0x3F) as usize] as char);
        out.push(TABLE[((triple >> 12) & 0x3F) as usize] as char);
        if chunk.len() > 1 {
            out.push(TABLE[((triple >> 6) & 0x3F) as usize] as char);
        } else {
            out.push('=');
        }
        if chunk.len() > 2 {
            out.push(TABLE[(triple & 0x3F) as usize] as char);
        } else {
            out.push('=');
        }
    }
    out
}

fn base64_decode(s: &str) -> Option<Vec<u8>> {
    let clean: Vec<u8> = s
        .bytes()
        .filter(|b| !b.is_ascii_whitespace())
        .collect();
    if clean.is_empty() {
        return Some(Vec::new());
    }
    if !clean.len().is_multiple_of(4) {
        return None;
    }
    let (chunks, _) = clean.as_chunks::<4>();
    let mut out = Vec::with_capacity(chunks.len() * 3);
    let total_chunks = chunks.len();
    for (idx, chunk) in chunks.iter().enumerate() {
        let is_last = idx + 1 == total_chunks;
        let v0 = b64_val(chunk[0])?;
        let v1 = b64_val(chunk[1])?;
        let pad2 = chunk[2] == b'=';
        let pad3 = chunk[3] == b'=';
        if (pad2 || pad3) && !is_last {
            return None;
        }
        if pad2 && !pad3 {
            return None;
        }
        let v2 = if pad2 { 0 } else { b64_val(chunk[2])? };
        let v3 = if pad3 { 0 } else { b64_val(chunk[3])? };
        let triple = (u32::from(v0) << 18)
            | (u32::from(v1) << 12)
            | (u32::from(v2) << 6)
            | u32::from(v3);
        out.push(((triple >> 16) & 0xFF) as u8);
        if !pad2 {
            out.push(((triple >> 8) & 0xFF) as u8);
        }
        if !pad3 {
            out.push((triple & 0xFF) as u8);
        }
    }
    Some(out)
}

fn b64_val(b: u8) -> Option<u8> {
    match b {
        b'A'..=b'Z' => Some(b - b'A'),
        b'a'..=b'z' => Some(b - b'a' + 26),
        b'0'..=b'9' => Some(b - b'0' + 52),
        b'+' => Some(62),
        b'/' => Some(63),
        _ => None,
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::sync::mpsc;

    #[test]
    fn parses_utf8_bom_case_insensitive_bools_and_desk_prev_roundtrip() {
        let tmp = std::env::temp_dir().join(format!("tyg_rs_t1_{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&tmp);
        std::fs::create_dir_all(&tmp).unwrap();
        std::fs::write(
            tmp.join("settings.ini"),
            "\u{feff}Accent=#4C8DFF\r\ndockbar.on=true\r\nbar.menus=0\r\n",
        )
        .unwrap();

        let mut s = SettingsStore::load_from(&tmp);
        assert_eq!(s.get("accent", ""), "#4C8DFF");
        assert!(s.get_bool("DOCKBAR.ON", false));
        assert!(!s.get_bool("bar.menus", true));

        s.set_str("place", "left");
        s.set_bool("dockbar.on", false);
        s.set_desk_mode(true);
        assert_eq!(s.get("desk", ""), "bar");
        assert!(s.get_bool("dockbar.on", false));
        assert!(s.get_bool("dockbar.replace", false));
        assert_eq!(s.get("place", ""), "top");

        s.set_desk_mode(false);
        assert_eq!(s.get("desk", ""), "biasa");
        assert!(!s.get_bool("dockbar.on", true));
        assert_eq!(s.get("place", ""), "left");
        assert!(!s.has("desk.prev"));

        s.save().unwrap();
        assert!(
            !s.should_reload_on_fs_event(),
            "self-save must not trigger watcher reload"
        );
        std::fs::write(tmp.join("settings.ini"), "desk=bar\r\n").unwrap();
        assert!(
            s.should_reload_on_fs_event(),
            "external edit must trigger watcher reload"
        );

        let enc = dpapi_protect(b"gsk_secret_123").unwrap();
        assert_eq!(dpapi_unprotect(&enc).unwrap(), b"gsk_secret_123");
        let _ = std::fs::remove_dir_all(&tmp);
    }

    #[test]
    fn saves_case_insensitively_sorted_bools_ints_and_filters_comments() {
        let tmp = std::env::temp_dir().join(format!("tyg_rs_t1_sort_{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&tmp);
        std::fs::create_dir_all(&tmp).unwrap();
        std::fs::write(
            tmp.join("settings.ini"),
            "# comment\r\n\r\nzebra=42\r\nAlpha=true\r\nbeta=false\r\n",
        )
        .unwrap();

        let mut s = SettingsStore::load_from(&tmp);
        assert!(!s.is_fresh());
        assert_eq!(s.get_int("ZEBRA", 0), 42);
        assert_eq!(s.get_int("missing", -7), -7);
        assert!(s.get_bool("alpha", false));
        assert!(!s.get_bool("BETA", true));

        s.set_bool("Alpha", true);
        s.set_bool("beta", false);
        s.save().unwrap();

        let disk = std::fs::read_to_string(tmp.join("settings.ini")).unwrap();
        assert_eq!(disk, "Alpha=1\r\nbeta=0\r\nzebra=42\r\n");
        let _ = std::fs::remove_dir_all(&tmp);
    }

    #[test]
    fn directory_watcher_notifies_on_external_settings_change_and_stops_cleanly() {
        let tmp = std::env::temp_dir().join(format!("tyg_rs_t1_watch_{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&tmp);
        std::fs::create_dir_all(&tmp).unwrap();

        let mut store = SettingsStore::load_from(&tmp);
        assert!(store.is_fresh());
        store.set_str("desk", "biasa");
        store.save().unwrap();

        let (tx, rx) = mpsc::channel();
        let watcher = SettingsWatcher::start(&tmp, move || {
            let _ = tx.send(());
        })
        .unwrap();

        // Give ReadDirectoryChangesW a moment to arm before mutating settings.ini.
        thread::sleep(Duration::from_millis(40));
        store.set_bool("bar.hide", true);
        store.save().unwrap();
        let _ = rx.recv_timeout(Duration::from_millis(500));
        assert!(
            !store.should_reload_on_fs_event(),
            "self-save event must be filtered out"
        );

        std::fs::write(tmp.join("settings.ini"), "bar.hide=0\r\ndesk=bar\r\n").unwrap();
        rx.recv_timeout(Duration::from_secs(2))
            .expect("watcher should fire on external settings.ini write");
        assert!(store.should_reload_on_fs_event());
        store.reload();
        assert_eq!(store.get("desk", ""), "bar");
        assert!(!store.get_bool("bar.hide", true));

        drop(watcher);
        let _ = std::fs::remove_dir_all(&tmp);
    }

    #[test]
    fn dpapi_handles_empty_and_rejects_corrupt_ciphertext() {
        let enc_empty = dpapi_protect(b"").unwrap();
        assert_eq!(dpapi_unprotect(&enc_empty).unwrap(), b"");
        assert!(dpapi_unprotect(b"not-a-valid-dpapi-blob").is_err());
    }
}
