// Hybrid mode: tyg-rs.exe runs beside the C# Tyg, which launches it with --companion --parent <pid>.
// C# finds the hidden message window, asks what this build can take over, and keeps its own
// hooks for everything not claimed. The companion quits as soon as its parent does.
use windows::core::{w, Result, PCWSTR};
use windows::Win32::Foundation::{CloseHandle, HANDLE, HWND, LPARAM, LRESULT, WAIT_OBJECT_0, WPARAM};
use windows::Win32::System::LibraryLoader::GetModuleHandleW;
use windows::Win32::System::Threading::{OpenProcess, PROCESS_SYNCHRONIZE};
use windows::Win32::UI::WindowsAndMessaging::{
    CreateWindowExW, DefWindowProcW, DestroyWindow, DispatchMessageW, MsgWaitForMultipleObjects, PeekMessageW,
    PostQuitMessage, RegisterClassExW, RegisterWindowMessageW, TranslateMessage, HWND_MESSAGE, MSG, PM_REMOVE,
    QS_ALLINPUT, WINDOW_EX_STYLE, WINDOW_STYLE, WM_CLOSE, WM_DESTROY, WM_QUIT, WNDCLASSEXW,
};

use crate::memory::MemoryGuard;

// Class and registered message the C# side looks for (src/Companion.cs)
pub const WINDOW_CLASS: &str = "TygCompanion";
pub const HELLO_MESSAGE: &str = "TygCompanionHello";
// Bumped whenever the handshake or a claimed feature changes meaning
pub const PROTOCOL: u32 = 1;

pub mod caps {
    pub const TOUCHPAD: u32 = 1;
    pub const ALTTAB: u32 = 2;
}

// H1: nothing is taken over yet, so C# keeps both hooks
pub const CLAIMED: u32 = 0;

// Reply to TygCompanionHello: protocol in the high word, claimed features in the low word.
// A C# build speaking another protocol gets 0 and keeps its own hooks.
pub fn hello_reply(asked_protocol: usize, claimed: u32) -> isize {
    if asked_protocol != PROTOCOL as usize {
        return 0;
    }
    ((PROTOCOL << 16) | (claimed & 0xffff)) as isize
}

thread_local! {
    static HELLO: std::cell::Cell<u32> = const { std::cell::Cell::new(0) };
}

extern "system" fn wndproc(hwnd: HWND, msg: u32, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
    let hello = HELLO.with(|h| h.get());
    if hello != 0 && msg == hello {
        return LRESULT(hello_reply(wparam.0, CLAIMED));
    }
    unsafe {
        match msg {
            WM_CLOSE => {
                let _ = DestroyWindow(hwnd);
                LRESULT(0)
            }
            WM_DESTROY => {
                PostQuitMessage(0);
                LRESULT(0)
            }
            _ => DefWindowProcW(hwnd, msg, wparam, lparam),
        }
    }
}

fn create_window() -> Result<HWND> {
    unsafe {
        let instance = GetModuleHandleW(None)?;
        let class: Vec<u16> = WINDOW_CLASS.encode_utf16().chain(Some(0)).collect();
        let wc = WNDCLASSEXW {
            cbSize: std::mem::size_of::<WNDCLASSEXW>() as u32,
            lpfnWndProc: Some(wndproc),
            hInstance: instance.into(),
            lpszClassName: PCWSTR(class.as_ptr()),
            ..Default::default()
        };
        RegisterClassExW(&wc);
        // Message-only: never on screen, never in Alt-Tab, still found by FindWindowEx(HWND_MESSAGE)
        CreateWindowExW(
            WINDOW_EX_STYLE(0),
            PCWSTR(class.as_ptr()),
            w!("TygCompanion"),
            WINDOW_STYLE(0),
            0,
            0,
            0,
            0,
            Some(HWND_MESSAGE),
            None,
            Some(instance.into()),
            None,
        )
    }
}

struct Parent(HANDLE);

impl Drop for Parent {
    fn drop(&mut self) {
        unsafe {
            let _ = CloseHandle(self.0);
        }
    }
}

// Pumps messages until WM_CLOSE or the parent process exits. A parent that is already gone
// (or cannot be opened) ends the companion at once: it never outlives its C# Tyg.
pub fn run(parent_pid: Option<u32>) -> Result<()> {
    let parent = match parent_pid {
        Some(pid) => match unsafe { OpenProcess(PROCESS_SYNCHRONIZE, false, pid) } {
            Ok(h) => Some(Parent(h)),
            Err(_) => return Ok(()),
        },
        None => None,
    };
    let hello = unsafe { RegisterWindowMessageW(w!("TygCompanionHello")) };
    HELLO.with(|h| h.set(hello));
    let _hwnd = create_window()?;
    MemoryGuard::trim_now();

    let handles: Vec<HANDLE> = parent.iter().map(|p| p.0).collect();
    let mut msg = MSG::default();
    loop {
        let r = unsafe { MsgWaitForMultipleObjects(Some(&handles), false, u32::MAX, QS_ALLINPUT) };
        if !handles.is_empty() && r == WAIT_OBJECT_0 {
            // C# Tyg is gone
            return Ok(());
        }
        unsafe {
            while PeekMessageW(&mut msg, None, 0, 0, PM_REMOVE).as_bool() {
                if msg.message == WM_QUIT {
                    return Ok(());
                }
                let _ = TranslateMessage(&msg);
                DispatchMessageW(&msg);
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn hello_reply_carries_protocol_and_claims() {
        assert_eq!(hello_reply(1, 0), 0x1_0000);
        assert_eq!(hello_reply(1, caps::TOUCHPAD | caps::ALTTAB), 0x1_0003);
        assert_eq!(hello_reply(2, caps::TOUCHPAD), 0, "other protocol: C# keeps its hooks");
        assert_eq!(hello_reply(0, 0), 0);
        assert_eq!(HELLO_MESSAGE, "TygCompanionHello");
    }
}
