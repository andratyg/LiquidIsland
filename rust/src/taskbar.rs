use std::sync::atomic::{AtomicIsize, Ordering};
use std::sync::Mutex;

use windows::core::{w, PCWSTR};
use windows::Win32::Foundation::{HWND, LPARAM};
use windows::Win32::Graphics::Gdi::{MonitorFromWindow, MONITOR_DEFAULTTONEAREST};
use windows::Win32::UI::Accessibility::{SetWinEventHook, UnhookWinEvent, HWINEVENTHOOK};
use windows::Win32::UI::Shell::{SHAppBarMessage, ABM_GETSTATE, ABM_SETSTATE, APPBARDATA};
use windows::Win32::UI::WindowsAndMessaging::{
    FindWindowExW, GetWindowThreadProcessId, IsWindowVisible, SetWindowPos, ShowWindow, HWND_TOPMOST, SWP_NOACTIVATE,
    SWP_NOMOVE, SWP_NOSIZE, SW_HIDE, SW_SHOWNA,
};

use crate::config::SettingsStore;
use crate::lifecycle::dry_mode;

// settings.ini keys shared with src/Taskbar.cs, so either binary can give the bar back
pub const KEY_HIDDEN: &str = "dockbar.taskbar.hidden";
pub const KEY_STATE: &str = "dockbar.taskbar.state";

const ABS_AUTOHIDE: isize = 1;
const EVENT_OBJECT_SHOW: u32 = 0x8002;
const OBJID_WINDOW: i32 = 0;

static HOOK: AtomicIsize = AtomicIsize::new(0);
static WATCHED: Mutex<Vec<isize>> = Mutex::new(Vec::new());

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct BarInfo {
    pub hwnd: isize,
    pub monitor: isize,
    pub visible: bool,
}

// Bars on the dock's monitor hide; a bar the dock left behind comes back
pub fn plan_hide(bars: &[BarInfo], dock_monitor: isize) -> (Vec<isize>, Vec<isize>) {
    let mut hide = Vec::new();
    let mut show = Vec::new();
    for b in bars {
        if dock_monitor == 0 || b.monitor == dock_monitor {
            hide.push(b.hwnd);
        } else if !b.visible {
            show.push(b.hwnd);
        }
    }
    (hide, show)
}

fn hwnd(h: isize) -> HWND {
    HWND(h as *mut _)
}

fn find_all(class: PCWSTR) -> Vec<isize> {
    let mut out = Vec::new();
    let mut after: Option<HWND> = None;
    loop {
        let Ok(h) = (unsafe { FindWindowExW(None, after, class, PCWSTR::null()) }) else { break };
        if h.is_invalid() {
            break;
        }
        out.push(h.0 as isize);
        after = Some(h);
    }
    out
}

fn pid_of(h: isize) -> u32 {
    let mut pid = 0u32;
    unsafe { GetWindowThreadProcessId(hwnd(h), Some(&mut pid)) };
    pid
}

// Our own tray stand-in shares the class; Explorer's bar is the other process's
fn explorer_bar() -> Option<isize> {
    find_all(w!("Shell_TrayWnd")).into_iter().find(|&h| pid_of(h) != std::process::id())
}

fn all_bars() -> Vec<isize> {
    let mut v: Vec<isize> = explorer_bar().into_iter().collect();
    v.extend(find_all(w!("Shell_SecondaryTrayWnd")));
    v
}

fn bar_info(h: isize) -> BarInfo {
    unsafe {
        BarInfo {
            hwnd: h,
            monitor: MonitorFromWindow(hwnd(h), MONITOR_DEFAULTTONEAREST).0 as isize,
            visible: IsWindowVisible(hwnd(h)).as_bool(),
        }
    }
}

fn appbar_state(bar: isize) -> isize {
    let mut abd = APPBARDATA { cbSize: std::mem::size_of::<APPBARDATA>() as u32, hWnd: hwnd(bar), ..Default::default() };
    unsafe { SHAppBarMessage(ABM_GETSTATE, &mut abd) as isize }
}

fn set_appbar_state(bar: isize, state: isize) {
    let mut abd = APPBARDATA {
        cbSize: std::mem::size_of::<APPBARDATA>() as u32,
        hWnd: hwnd(bar),
        lParam: LPARAM(state),
        ..Default::default()
    };
    unsafe { SHAppBarMessage(ABM_SETSTATE, &mut abd) };
}

unsafe extern "system" fn on_show(_: HWINEVENTHOOK, _: u32, h: HWND, obj: i32, _: i32, _: u32, _: u32) {
    if obj != OBJID_WINDOW {
        return;
    }
    let mine = WATCHED.try_lock().map(|w| w.contains(&(h.0 as isize))).unwrap_or(false);
    if mine {
        let _ = ShowWindow(h, SW_HIDE);
    }
}

fn unwatch() {
    let old = HOOK.swap(0, Ordering::AcqRel);
    if old != 0 {
        unsafe {
            let _ = UnhookWinEvent(HWINEVENTHOOK(old as *mut _));
        }
    }
    if let Ok(mut w) = WATCHED.lock() {
        w.clear();
    }
}

// Explorer re-shows its bar for Start and flyouts: hide it again at once
fn watch(main: isize, mine: Vec<isize>) {
    if let Ok(mut w) = WATCHED.lock() {
        *w = mine;
    }
    let pid = pid_of(main);
    let h = unsafe { SetWinEventHook(EVENT_OBJECT_SHOW, EVENT_OBJECT_SHOW, None, Some(on_show), pid, 0, 0) };
    HOOK.store(h.0 as isize, Ordering::Release);
}

pub struct TaskbarController {
    dry: bool,
    monitor: isize,
}

impl Default for TaskbarController {
    fn default() -> Self {
        Self::new()
    }
}

impl TaskbarController {
    pub fn new() -> Self {
        Self { dry: dry_mode(), monitor: 0 }
    }

    fn mine(&self) -> Vec<isize> {
        let infos: Vec<BarInfo> = all_bars().into_iter().map(bar_info).collect();
        plan_hide(&infos, self.monitor).0
    }

    // Taskbar.Hide: auto-hide frees the work area, SW_HIDE stops it peeking back
    pub fn hide_and_watch(&mut self, s: &mut SettingsStore, dock_monitor: isize) {
        if self.dry {
            return;
        }
        self.monitor = dock_monitor;
        let Some(main) = explorer_bar() else { return };
        if !s.get_bool(KEY_HIDDEN, false) {
            s.set_int(KEY_STATE, appbar_state(main) as i32);
            s.set_bool(KEY_HIDDEN, true);
            let _ = s.save();
        }
        set_appbar_state(main, appbar_state(main) | ABS_AUTOHIDE);
        let infos: Vec<BarInfo> = all_bars().into_iter().map(bar_info).collect();
        let (hide, show) = plan_hide(&infos, self.monitor);
        unsafe {
            for &h in &hide {
                let _ = ShowWindow(hwnd(h), SW_HIDE);
            }
            for &h in &show {
                let _ = ShowWindow(hwnd(h), SW_SHOWNA);
            }
        }
        // Bars change after an Explorer restart: watch the current ones
        unwatch();
        watch(main, hide);
    }

    pub fn rehide_if_showing(&self) -> bool {
        if self.dry {
            return false;
        }
        let mine = self.mine();
        let showing = mine.iter().any(|&h| unsafe { IsWindowVisible(hwnd(h)).as_bool() });
        if showing {
            for &h in &mine {
                unsafe {
                    let _ = ShowWindow(hwnd(h), SW_HIDE);
                }
            }
        }
        showing
    }

    pub fn restore_all(&mut self, s: &mut SettingsStore) {
        if self.dry {
            return;
        }
        restore_with(s);
    }

    // Every bar visible, whatever was remembered
    pub fn show_all() {
        for h in all_bars() {
            unsafe {
                let _ = ShowWindow(hwnd(h), SW_SHOWNA);
            }
        }
    }
}

// Taskbar.Restore
fn restore_with(s: &mut SettingsStore) {
    unwatch();
    if !s.get_bool(KEY_HIDDEN, false) {
        return;
    }
    if let Some(main) = explorer_bar() {
        set_appbar_state(main, s.get_int(KEY_STATE, 0) as isize);
    }
    for h in all_bars() {
        unsafe {
            let _ = ShowWindow(hwnd(h), SW_SHOWNA);
            let _ = SetWindowPos(hwnd(h), Some(HWND_TOPMOST), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
    }
    s.set_bool(KEY_HIDDEN, false);
    let _ = s.save();
}

// Never leave the user without a taskbar, even on a panic
pub fn install_panic_hook() {
    if dry_mode() {
        return;
    }
    let prev = std::panic::take_hook();
    std::panic::set_hook(Box::new(move |info| {
        let _ = std::panic::catch_unwind(|| {
            let mut s = SettingsStore::load();
            restore_with(&mut s);
        });
        prev(info);
    }));
}

#[cfg(test)]
mod tests {
    use super::*;

    fn bar(h: isize, m: isize, v: bool) -> BarInfo {
        BarInfo { hwnd: h, monitor: m, visible: v }
    }

    #[test]
    fn hide_plan_targets_dock_monitor_and_returns_bars_left_behind() {
        let bars = [bar(1, 10, true), bar(2, 20, false), bar(3, 20, true), bar(4, 10, false)];
        let (hide, show) = plan_hide(&bars, 10);
        assert_eq!(hide, vec![1, 4]);
        assert_eq!(show, vec![2], "hidden bar on the other screen comes back; visible one untouched");

        let (all, none) = plan_hide(&bars, 0);
        assert_eq!(all, vec![1, 2, 3, 4], "no monitor known: every bar");
        assert!(none.is_empty());
    }

    #[test]
    fn dry_restore_leaves_shared_settings_alone() {
        let tmp = std::env::temp_dir().join(format!("tyg_rs_t2_tb_{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&tmp);
        std::fs::create_dir_all(&tmp).unwrap();
        let mut s = SettingsStore::load_from(&tmp);
        s.set_bool(KEY_HIDDEN, true);
        s.set_int(KEY_STATE, 2);
        let mut tb = TaskbarController { dry: true, monitor: 0 };
        tb.restore_all(&mut s);
        tb.hide_and_watch(&mut s, 0);
        assert!(!tb.rehide_if_showing());
        assert!(s.get_bool(KEY_HIDDEN, false), "dry mode must not touch a live Tyg's taskbar state");
        assert_eq!(s.get_int(KEY_STATE, 0), 2);
        let _ = std::fs::remove_dir_all(&tmp);
    }
}
