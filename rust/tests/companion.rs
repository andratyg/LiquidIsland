// Runs the real tyg-rs.exe in companion mode, the way src/Companion.cs launches it
use std::path::PathBuf;
use std::process::{Child, Command};
use std::time::{Duration, Instant};

use windows::core::{w, PCWSTR};
use windows::Win32::Foundation::{HWND, LPARAM, WPARAM};
use windows::Win32::UI::WindowsAndMessaging::{
    FindWindowExW, GetWindowThreadProcessId, RegisterWindowMessageW, SendMessageTimeoutW, HWND_MESSAGE, SMTO_ABORTIFHUNG,
};

fn test_dir(tag: &str) -> PathBuf {
    let d = std::env::temp_dir().join(format!("tyg_rs_companion_{tag}_{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&d);
    std::fs::create_dir_all(&d).unwrap();
    d
}

// Stand-in for the C# Tyg: lives about `secs` seconds
fn fake_parent(secs: u32) -> Child {
    Command::new("ping").args(["-n", &(secs + 1).to_string(), "127.0.0.1"]).stdout(std::process::Stdio::null()).spawn().unwrap()
}

fn companion(dir: &PathBuf, parent: Option<u32>) -> Child {
    let mut c = Command::new(env!("CARGO_BIN_EXE_tyg-rs"));
    c.env("TYG_DIR", dir).arg("--companion");
    if let Some(p) = parent {
        c.args(["--parent", &p.to_string()]);
    }
    c.spawn().unwrap()
}

// Same lookup as Companion.cs: message-only windows of that class, owned by that pid
fn find_window(pid: u32, timeout: Duration) -> Option<HWND> {
    let end = Instant::now() + timeout;
    while Instant::now() < end {
        let mut after: Option<HWND> = None;
        loop {
            let h = unsafe { FindWindowExW(Some(HWND_MESSAGE), after, w!("TygCompanion"), PCWSTR::null()) };
            let Ok(h) = h else { break };
            let mut owner = 0u32;
            unsafe { GetWindowThreadProcessId(h, Some(&mut owner)) };
            if owner == pid {
                return Some(h);
            }
            after = Some(h);
        }
        std::thread::sleep(Duration::from_millis(50));
    }
    None
}

fn hello(h: HWND, protocol: usize) -> isize {
    let msg = unsafe { RegisterWindowMessageW(w!("TygCompanionHello")) };
    let mut result = 0usize;
    let ok = unsafe { SendMessageTimeoutW(h, msg, WPARAM(protocol), LPARAM(0), SMTO_ABORTIFHUNG, 1000, Some(&mut result)) };
    assert!(ok.0 != 0, "companion answered within 1 s");
    result as isize
}

fn wait_exit(child: &mut Child, timeout: Duration) -> Option<i32> {
    let end = Instant::now() + timeout;
    while Instant::now() < end {
        if let Some(s) = child.try_wait().unwrap() {
            return s.code();
        }
        std::thread::sleep(Duration::from_millis(50));
    }
    None
}

#[test]
fn companion_answers_hello_and_quits_with_its_parent() {
    let dir = test_dir("life");
    let mut parent = fake_parent(3);
    let mut comp = companion(&dir, Some(parent.id()));
    let h = find_window(comp.id(), Duration::from_secs(5)).expect("message window appears");

    assert_eq!(hello(h, 1), 0x1_0000, "protocol 1, nothing claimed yet in H1");
    assert_eq!(hello(h, 99), 0, "unknown protocol is refused");

    let mut second = companion(&dir, Some(parent.id()));
    assert_eq!(wait_exit(&mut second, Duration::from_secs(5)), Some(0), "one companion per Tyg");
    assert!(comp.try_wait().unwrap().is_none(), "the first one keeps running");

    let _ = parent.wait();
    let t = Instant::now();
    assert_eq!(wait_exit(&mut comp, Duration::from_secs(3)), Some(0), "companion follows its parent out");
    assert!(t.elapsed() < Duration::from_secs(2));
    let _ = std::fs::remove_dir_all(&dir);
}

#[test]
fn companion_without_a_live_parent_never_starts() {
    let dir = test_dir("orphan");
    let mut gone = fake_parent(0);
    let pid = gone.id();
    let _ = gone.wait();
    let mut comp = companion(&dir, Some(pid));
    assert_eq!(wait_exit(&mut comp, Duration::from_secs(3)), Some(0), "dead parent: exit at once");
    let _ = std::fs::remove_dir_all(&dir);
}
