// Stage 1 window: the compact island pill, the tray icon and the shared menu on one message loop
use std::cell::RefCell;
use std::time::{Duration, Instant};

use windows::core::{w, Result, PCWSTR};
use windows::Win32::Foundation::{HWND, LPARAM, LRESULT, POINT, RECT, WPARAM};
use windows::Win32::Graphics::Direct2D::Common::D2D_RECT_F;
use windows::Win32::Graphics::Direct2D::{
    ID2D1DCRenderTarget, D2D1_DRAW_TEXT_OPTIONS_NONE, D2D1_ROUNDED_RECT, D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE,
};
use windows::Win32::Graphics::DirectWrite::{
    IDWriteTextFormat, DWRITE_FONT_STRETCH_NORMAL, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_WEIGHT_SEMI_BOLD,
    DWRITE_MEASURING_MODE_NATURAL, DWRITE_PARAGRAPH_ALIGNMENT_CENTER, DWRITE_TEXT_ALIGNMENT_CENTER,
};
use windows::Win32::Graphics::Gdi::{GetMonitorInfoW, MonitorFromPoint, MonitorFromWindow, HMONITOR, MONITORINFO, MONITOR_DEFAULTTONEAREST, MONITOR_DEFAULTTOPRIMARY};
use windows::Win32::System::LibraryLoader::GetModuleHandleW;
use windows::Win32::System::SystemInformation::{GetLocalTime, GetTickCount};
use windows::Win32::UI::HiDpi::{GetDpiForMonitor, MDT_EFFECTIVE_DPI};
use windows::Win32::UI::Input::KeyboardAndMouse::{GetLastInputInfo, LASTINPUTINFO};
use windows::Win32::UI::Shell::{SHQueryUserNotificationState, ShellExecuteW, QUNS_PRESENTATION_MODE, QUNS_RUNNING_D3D_FULL_SCREEN};
use windows::Win32::UI::WindowsAndMessaging::{
    CreateWindowExW, DefWindowProcW, DestroyWindow, DispatchMessageW, GetClassNameW, GetCursorPos, GetForegroundWindow,
    GetMessageW, GetWindowLongW, GetWindowRect, KillTimer, LoadCursorW, MessageBoxW, PostMessageW, PostQuitMessage,
    RegisterClassExW, RegisterWindowMessageW, SetTimer, SetWindowPos, ShowWindow, TranslateMessage, GWL_STYLE,
    HWND_TOPMOST, IDC_ARROW, MB_ICONWARNING, MB_OK, MSG, SWP_NOACTIVATE, SW_HIDE, SW_SHOWNORMAL, SW_SHOWNOACTIVATE,
    WM_APP, WM_CLOSE, WM_CONTEXTMENU, WM_DESTROY, WM_DISPLAYCHANGE, WM_DPICHANGED, WM_ENDSESSION, WM_LBUTTONUP,
    WM_QUERYENDSESSION, WM_RBUTTONUP, WM_SETTINGCHANGE, WM_TIMER, WM_USER, WNDCLASSEXW, WS_CAPTION, WS_EX_LAYERED,
    WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW, WS_EX_TOPMOST, WS_POPUP,
};

use crate::anim::{MotionPrefs, Spring};
use crate::config::{SettingsStore, SettingsWatcher};
use crate::geom::Rect;
use crate::gfx::{color, D2dEngine, DibSurface, PresentMode};
use crate::island_stub::{
    aim_at, blink_close, clock_text, compute_pill_bounds, eye_fold, sense_sig, Place, PillParams, EYE_GAP, EYE_REACH_X,
    EYE_W,
};
use crate::lang::Lang;
use crate::lifecycle::{self, ISLAND_TITLE};
use crate::memory::MemoryGuard;
use crate::taskbar::TaskbarController;
use crate::tray_icon::{apply_toggle, build_menu, show_menu, AppTrayIcon, MenuCommand};

const WM_APP_SETTINGS: u32 = WM_APP + 1;
const WM_APP_TRAY: u32 = WM_APP + 2;
const NIN_SELECT: u32 = WM_USER;
const NIN_KEYSELECT: u32 = WM_USER + 1;

const TIMER_TICK: usize = 1;
const TIMER_FRAME: usize = 2;
// Eyes.cs EyeSenseFps 10; the clock face only needs the fullscreen check
const TICK_EYES_MS: u32 = 100;
const TICK_CLOCK_MS: u32 = 350;
const FRAME_MS: u32 = 16;
const FULLSCREEN_EVERY: Duration = Duration::from_millis(350);

// Ink.Base dark tone: black glass, white ink
const BG: (f32, f32, f32) = (0.0, 0.0, 0.0);
const INK: (f32, f32, f32) = (1.0, 1.0, 1.0);

// Small xorshift: blink and glance timing only
struct Rng(u64);

impl Rng {
    fn seeded() -> Self {
        let t = std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).map_or(1, |d| d.as_nanos() as u64);
        Self(t | 1)
    }

    fn unit(&mut self) -> f64 {
        self.0 ^= self.0 << 13;
        self.0 ^= self.0 >> 7;
        self.0 ^= self.0 << 17;
        (self.0 >> 11) as f64 / (1u64 << 53) as f64
    }

    fn between(&mut self, a: f64, b: f64) -> f64 {
        a + (b - a) * self.unit()
    }
}

#[derive(Debug, Clone, Copy, PartialEq)]
struct EyeFrame {
    look_x: f32,
    look_y: f32,
    close: f32,
    lid: f32,
}

// Eyes.cs PaintEyes without moods: blink, glance, track, doze
struct EyeAnim {
    look_x: Spring,
    look_y: Spring,
    lid: Spring,
    gaze_mode: i32,
    blink_at: Option<Instant>,
    blink_twice: bool,
    saccade_at: Option<Instant>,
    saccade_back: Instant,
    saccading: bool,
    saccade: (f32, f32),
    last_step: Option<Instant>,
    drowsy: bool,
    drowsy_checked: Option<Instant>,
}

fn secs(d: f64) -> Duration {
    Duration::from_secs_f64(d.max(0.0))
}

impl EyeAnim {
    fn new() -> Self {
        // Lid: K 60, D 15
        let lid_omega = 60f32.sqrt();
        Self {
            look_x: Spring::new(1.0 / 0.24, 0.88, 0.0).with_epsilon(0.04),
            look_y: Spring::new(1.0 / 0.24, 0.88, 0.0).with_epsilon(0.04),
            lid: Spring::new(lid_omega / std::f32::consts::TAU, 15.0 / (2.0 * lid_omega), 0.0).with_epsilon(0.01),
            gaze_mode: -1,
            blink_at: None,
            blink_twice: false,
            saccade_at: None,
            saccade_back: Instant::now(),
            saccading: false,
            saccade: (0.0, 0.0),
            last_step: None,
            drowsy: false,
            drowsy_checked: None,
        }
    }

    fn gaze(&mut self, mode: i32, m: &MotionPrefs) {
        if mode == self.gaze_mode {
            return;
        }
        self.gaze_mode = mode;
        let response = match mode {
            1 => 0.12,
            2 => 0.45,
            _ => 0.24,
        };
        let damping = if mode == 2 { 1.0 } else { 0.88 };
        let freq = 1.0 / m.response(response).max(0.05);
        self.look_x.tune(freq, m.damping(damping));
        self.look_y.tune(freq, m.damping(damping));
    }

    fn next_blink(&mut self, now: Instant, slow: bool, reduced: bool, rng: &mut Rng) {
        let wait = if slow {
            rng.between(3.0, 6.0)
        } else if reduced {
            rng.between(4.0, 8.0)
        } else {
            rng.between(2.5, 6.0)
        };
        self.blink_at = Some(now + secs(wait));
        self.blink_twice = !slow && !reduced && rng.unit() < 0.18;
    }

    fn blink(&mut self, now: Instant, slow: bool, reduced: bool, rng: &mut Rng) -> f32 {
        let at = match self.blink_at {
            Some(at) => at,
            None => {
                self.next_blink(now, slow, reduced, rng);
                return 0.0;
            }
        };
        if now < at {
            return 0.0;
        }
        match blink_close(now.duration_since(at).as_secs_f32(), self.blink_twice, slow, reduced) {
            Some(c) => c,
            None => {
                self.next_blink(now, slow, reduced, rng);
                0.0
            }
        }
    }

    // Long without input, or late at night
    fn drowsy(&mut self, now: Instant) -> bool {
        if self.drowsy_checked.is_some_and(|t| now.duration_since(t) < Duration::from_secs(1)) {
            return self.drowsy;
        }
        self.drowsy_checked = Some(now);
        let hour = unsafe { GetLocalTime() }.wHour;
        self.drowsy = !(5..23).contains(&hour) || idle_seconds() > 300.0;
        self.drowsy
    }

    fn glance(&mut self, now: Instant, m: &MotionPrefs, rng: &mut Rng) -> (f32, f32) {
        let at = *self.saccade_at.get_or_insert_with(|| now + secs(rng.between(5.0, 10.0)));
        if !self.saccading && now >= at {
            self.saccading = true;
            self.saccade_back = now + secs(rng.between(0.6, 1.4));
            self.saccade = (rng.between(-2.4, 2.4) as f32, rng.between(-0.9, 0.9) as f32);
            self.gaze(1, m);
        } else if self.saccading && now >= self.saccade_back {
            self.saccading = false;
            self.saccade_at = Some(now + secs(rng.between(6.0, 12.0)));
            self.gaze(2, m);
        }
        if self.saccading {
            self.saccade
        } else {
            (0.0, 0.0)
        }
    }

    // One step; still means nothing moves until the next event
    fn step(&mut self, now: Instant, aim: Option<(f32, f32)>, m: &MotionPrefs, rng: &mut Rng) -> (EyeFrame, bool) {
        let dt = self.last_step.map_or(0.0, |t| now.duration_since(t).as_secs_f32().min(0.25));
        self.last_step = Some(now);
        let reduced = m.reduced;
        let sleepy = !reduced && self.drowsy(now);
        let (tx, ty) = if let Some(a) = aim.filter(|_| !reduced) {
            self.saccading = false;
            self.gaze(0, m);
            a
        } else if !reduced && !sleepy {
            self.glance(now, m, rng)
        } else {
            self.gaze(2, m);
            (0.0, 0.0)
        };
        self.look_x.set_target(tx);
        self.look_y.set_target(ty);
        self.look_x.step(dt, reduced);
        self.look_y.step(dt, reduced);
        self.lid.set_target(if sleepy { 1.0 } else { 0.0 });
        self.lid.step(dt, reduced);
        let close = self.blink(now, sleepy, reduced, rng);
        let still = self.look_x.settled() && self.look_y.settled() && self.lid.settled() && close <= 0.0;
        let frame = EyeFrame { look_x: self.look_x.value(), look_y: self.look_y.value(), close, lid: self.lid.value().clamp(0.0, 1.0) };
        (frame, still)
    }
}

fn idle_seconds() -> f64 {
    let mut info = LASTINPUTINFO { cbSize: std::mem::size_of::<LASTINPUTINFO>() as u32, dwTime: 0 };
    unsafe {
        if !GetLastInputInfo(&mut info).as_bool() {
            return 0.0;
        }
        GetTickCount().wrapping_sub(info.dwTime) as f64 / 1000.0
    }
}

fn local_hm() -> (u32, u32) {
    let t = unsafe { GetLocalTime() };
    (t.wHour as u32, t.wMinute as u32)
}

// TYG_TRACE=1: append diagnostics to tyg-rs.log beside settings.ini
fn trace(dir: &std::path::Path, line: &str) {
    if std::env::var_os("TYG_TRACE").is_none() {
        return;
    }
    use std::io::Write;
    if let Ok(mut f) = std::fs::OpenOptions::new().create(true).append(true).open(dir.join("tyg-rs.log")) {
        let _ = writeln!(f, "{line}");
    }
}

fn wide(s: &str) -> Vec<u16> {
    s.encode_utf16().chain(Some(0)).collect()
}

fn rect_of(r: RECT) -> Rect {
    Rect::new(r.left, r.top, r.right, r.bottom)
}

// Native.IsFullscreenOn: D3D fullscreen, presentation mode, or a captionless window covering the monitor
fn is_fullscreen_on(monitor: HMONITOR, own: HWND) -> bool {
    unsafe {
        if let Ok(state) = SHQueryUserNotificationState() {
            if state == QUNS_RUNNING_D3D_FULL_SCREEN || state == QUNS_PRESENTATION_MODE {
                return true;
            }
        }
        let front = GetForegroundWindow();
        if front.is_invalid() || front == own {
            return false;
        }
        let mut name = [0u16; 64];
        let n = GetClassNameW(front, &mut name).max(0) as usize;
        let class = String::from_utf16_lossy(&name[..n]);
        if ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"].contains(&class.as_str()) {
            return false;
        }
        if GetWindowLongW(front, GWL_STYLE) as u32 & WS_CAPTION.0 == WS_CAPTION.0 {
            return false;
        }
        let mut win = RECT::default();
        if GetWindowRect(front, &mut win).is_err() || MonitorFromWindow(front, MONITOR_DEFAULTTONEAREST) != monitor {
            return false;
        }
        let mut info = MONITORINFO { cbSize: std::mem::size_of::<MONITORINFO>() as u32, ..Default::default() };
        if !GetMonitorInfoW(monitor, &mut info).as_bool() {
            return false;
        }
        let s = info.rcMonitor;
        win.left <= s.left && win.top <= s.top && win.right >= s.right && win.bottom >= s.bottom
    }
}

fn primary_monitor() -> (HMONITOR, Rect, f32) {
    unsafe {
        let mon = MonitorFromPoint(POINT { x: 0, y: 0 }, MONITOR_DEFAULTTOPRIMARY);
        let mut info = MONITORINFO { cbSize: std::mem::size_of::<MONITORINFO>() as u32, ..Default::default() };
        let _ = GetMonitorInfoW(mon, &mut info);
        let (mut dx, mut dy) = (96u32, 96u32);
        let _ = GetDpiForMonitor(mon, MDT_EFFECTIVE_DPI, &mut dx, &mut dy);
        (mon, rect_of(info.rcMonitor), dx.max(48) as f32 / 96.0)
    }
}

// What a handler asks for once the app is no longer borrowed
enum After {
    Nothing,
    Menu,
}

struct App {
    hwnd: HWND,
    settings: SettingsStore,
    engine: D2dEngine,
    surface: DibSurface,
    tray: Option<AppTrayIcon>,
    _watcher: Option<SettingsWatcher>,
    memory: MemoryGuard,
    motion: MotionPrefs,
    params: PillParams,
    monitor: HMONITOR,
    bounds: Rect,
    eyes: EyeAnim,
    rng: Rng,
    follow: bool,
    sense: i32,
    shown: Option<EyeFrame>,
    clock: String,
    h24: bool,
    text: Option<(f32, bool, IDWriteTextFormat)>,
    fullscreen: bool,
    fs_checked: Option<Instant>,
    framing: bool,
    tick_ms: u32,
    taskbar_created: u32,
}

thread_local! {
    static APP: RefCell<Option<App>> = const { RefCell::new(None) };
}

// Busy (a modal menu loop re-entered the proc) means the message is dropped
fn with_app<R>(f: impl FnOnce(&mut App) -> R) -> Option<R> {
    APP.with(|cell| cell.try_borrow_mut().ok().and_then(|mut slot| slot.as_mut().map(f)))
}

impl App {
    fn read_prefs(&mut self) {
        Lang::set_english(self.settings.get("lang", "id") == "en");
        self.motion = MotionPrefs::read(&self.settings);
        self.follow = !self.motion.reduced && self.settings.get_bool("island.follow", true);
        self.h24 = self.settings.get_bool("clock.24", true);
        self.eyes.gaze_mode = -1;
        self.eyes.gaze(2, &self.motion);
    }

    fn relayout(&mut self) {
        let (mon, rect, scale) = primary_monitor();
        self.monitor = mon;
        self.params = PillParams::read(&self.settings, scale);
        self.bounds = compute_pill_bounds(rect, &self.params);
        trace(self.settings.dir(), &format!("layout monitor {rect:?} scale {} pill {:?}", scale, self.bounds));
        self.shown = None;
        self.clock.clear();
        let ms = if self.params.eyes { TICK_EYES_MS } else { TICK_CLOCK_MS };
        if ms != self.tick_ms {
            self.tick_ms = ms;
            unsafe { SetTimer(Some(self.hwnd), TIMER_TICK, ms, None) };
        }
        if !self.fullscreen {
            unsafe {
                let b = self.bounds;
                let _ = SetWindowPos(self.hwnd, Some(HWND_TOPMOST), b.left, b.top, b.width(), b.height(), SWP_NOACTIVATE);
            }
            self.paint(Instant::now());
        }
    }

    fn aim(&self) -> Option<(f32, f32)> {
        if !self.follow || !self.params.eyes {
            return None;
        }
        let mut c = POINT::default();
        unsafe { GetCursorPos(&mut c).ok()? };
        let b = self.bounds;
        let eye = (b.left as f32 + b.width() as f32 / 2.0, b.top as f32 + b.height() as f32 / 2.0);
        aim_at(eye, (c.x as f32, c.y as f32), self.params.scale)
    }

    fn set_framing(&mut self, on: bool) {
        if on == self.framing {
            return;
        }
        self.framing = on;
        unsafe {
            if on {
                SetTimer(Some(self.hwnd), TIMER_FRAME, FRAME_MS, None);
            } else {
                let _ = KillTimer(Some(self.hwnd), TIMER_FRAME);
            }
        }
    }

    fn check_fullscreen(&mut self, now: Instant) {
        if self.fs_checked.is_some_and(|t| now.duration_since(t) < FULLSCREEN_EVERY) {
            return;
        }
        self.fs_checked = Some(now);
        let fs = is_fullscreen_on(self.monitor, self.hwnd);
        if fs == self.fullscreen {
            return;
        }
        self.fullscreen = fs;
        trace(self.settings.dir(), &format!("fullscreen {fs}"));
        unsafe {
            if fs {
                let _ = ShowWindow(self.hwnd, SW_HIDE);
            } else {
                let _ = ShowWindow(self.hwnd, SW_SHOWNOACTIVATE);
            }
        }
        if fs {
            // Hidden surfaces keep no pixels
            self.surface.drop_pixels();
            self.set_framing(false);
            self.memory.request_trim(now);
        } else {
            self.relayout();
        }
    }

    fn tick(&mut self, now: Instant) {
        self.check_fullscreen(now);
        if !self.fullscreen {
            if self.params.eyes {
                let sig = sense_sig(self.aim());
                let blink_due = self.eyes.blink_at.is_some_and(|t| now >= t);
                let glance_due = if self.eyes.saccading { now >= self.eyes.saccade_back } else { self.eyes.saccade_at.is_some_and(|t| now >= t) };
                if sig != self.sense || blink_due || glance_due || self.shown.is_none() {
                    self.sense = sig;
                    self.paint(now);
                }
            } else {
                let (h, m) = local_hm();
                if clock_text(h, m, self.h24) != self.clock {
                    self.paint(now);
                }
            }
        }
        self.memory.poll_idle_trim(now);
    }

    fn text_format(&mut self) -> Option<IDWriteTextFormat> {
        let scale = self.params.scale;
        let side = self.params.place.on_side();
        if let Some((s, sd, f)) = &self.text {
            if *s == scale && *sd == side {
                return Some(f.clone());
            }
        }
        let size = if side { 13.0 } else { 14.0 } * scale;
        let f = unsafe {
            self.engine.dwrite.CreateTextFormat(
                w!("Segoe UI Variable Text"),
                None,
                DWRITE_FONT_WEIGHT_SEMI_BOLD,
                DWRITE_FONT_STYLE_NORMAL,
                DWRITE_FONT_STRETCH_NORMAL,
                size,
                w!(""),
            )
        }
        .ok()?;
        unsafe {
            let _ = f.SetTextAlignment(DWRITE_TEXT_ALIGNMENT_CENTER);
            let _ = f.SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
        }
        self.text = Some((scale, side, f.clone()));
        Some(f)
    }

    fn paint(&mut self, now: Instant) {
        if self.fullscreen {
            return;
        }
        let mut eye = None;
        if self.params.eyes {
            let aim = self.aim();
            let (frame, still) = self.eyes.step(now, aim, &self.motion, &mut self.rng);
            self.set_framing(!still);
            if self.shown == Some(frame) {
                return;
            }
            self.shown = Some(frame);
            eye = Some(frame);
        } else {
            let (h, m) = local_hm();
            self.clock = clock_text(h, m, self.h24);
            self.set_framing(false);
        }
        let format = if eye.is_none() { self.text_format() } else { None };
        let b = self.bounds;
        let p = self.params.clone();
        let clock = self.clock.clone();
        self.surface.ensure(b.width(), b.height());
        let drawn = self.surface.draw(&self.engine, |rt| draw_pill(rt, b.width() as f32, b.height() as f32, &p, eye, &clock, format.as_ref()));
        let shown = drawn.clone().and_then(|_| self.surface.present(self.hwnd, b.left, b.top, 255, PresentMode::LayeredAlpha));
        if let Err(e) = shown {
            trace(self.settings.dir(), &format!("paint {b:?}: draw {:?}, present {e}", drawn.err()));
        }
        self.memory.on_activity(now);
    }

    fn on_settings_changed(&mut self) {
        let changed = self.settings.should_reload_on_fs_event();
        trace(self.settings.dir(), &format!("settings event, changed {changed}"));
        if !changed {
            return;
        }
        self.settings.reload();
        self.read_prefs();
        self.relayout();
    }
}

fn draw_pill(rt: &ID2D1DCRenderTarget, w: f32, h: f32, p: &PillParams, eye: Option<EyeFrame>, clock: &str, format: Option<&IDWriteTextFormat>) {
    unsafe {
        rt.Clear(Some(&color(0.0, 0.0, 0.0, 0.0)));
        let Ok(bg) = rt.CreateSolidColorBrush(&color(BG.0, BG.1, BG.2, 1.0), None) else { return };
        let Ok(ink) = rt.CreateSolidColorBrush(&color(INK.0, INK.1, INK.2, 1.0), None) else { return };
        // Views.cs ViewRadius: idle is a full pill
        let r = if p.place.on_side() { w / 2.0 } else { h / 2.0 };
        let body = D2D_RECT_F { left: 0.0, top: 0.0, right: w, bottom: h };
        rt.FillRoundedRectangle(&D2D1_ROUNDED_RECT { rect: body, radiusX: r, radiusY: r }, &bg);
        // Docked: flat against the screen edge
        if p.docked {
            let edge = match p.place {
                Place::Left => Some(D2D_RECT_F { left: 0.0, top: 0.0, right: w / 2.0, bottom: h }),
                Place::Right => Some(D2D_RECT_F { left: w / 2.0, top: 0.0, right: w, bottom: h }),
                _ => Some(D2D_RECT_F { left: 0.0, top: 0.0, right: w, bottom: h / 2.0 }),
            };
            if let Some(e) = edge {
                rt.FillRectangle(&e, &bg);
            }
        }
        let k = p.scale;
        if let Some(f) = eye {
            // Eyes.cs PaintEyePair: parallax narrows the pair as it looks aside
            let side = (f.look_x.abs() / EYE_REACH_X).clamp(0.0, 1.0);
            let half = (EYE_GAP + EYE_W) / 2.0 * k * (1.0 - 0.06 * side);
            let cx = w / 2.0 + f.look_x * k;
            let cy = h / 2.0 + f.look_y * k;
            let snap = |v: f32| v.round();
            for dir in [-1.0f32, 1.0] {
                let x = cx + dir * half;
                let ew = EYE_W * k;
                let (top, hv) = eye_fold(cy, f.close, k);
                let (mut left, mut ew2, mut top2) = (x - ew / 2.0, ew, top);
                if f.close <= 0.0 {
                    left = snap(left);
                    ew2 = snap(ew2);
                    top2 = snap(top2);
                }
                // Dozing: the lid comes down from the top
                let lid_y = cy - crate::island_stub::EYE_H * k / 2.0 + f.lid * crate::island_stub::EYE_H * k * 0.5;
                let (y0, y1) = if f.lid > 0.02 && lid_y > top2 { (lid_y, top2 + hv) } else { (top2, top2 + hv) };
                if y1 - y0 < 0.5 {
                    continue;
                }
                let rr = (ew2.min(y1 - y0) / 2.0) * (1.0 - 0.5 * f.lid);
                let er = D2D_RECT_F { left, top: y0, right: left + ew2, bottom: y1 };
                rt.FillRoundedRectangle(&D2D1_ROUNDED_RECT { rect: er, radiusX: rr, radiusY: rr }, &ink);
            }
        } else if let Some(fmt) = format {
            rt.SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
            // Upright pill stacks hours over minutes
            let text = if p.place.on_side() { clock.replacen('.', "\n", 1) } else { clock.to_string() };
            let t: Vec<u16> = text.encode_utf16().collect();
            rt.DrawText(&t, fmt, &body, &ink, D2D1_DRAW_TEXT_OPTIONS_NONE, DWRITE_MEASURING_MODE_NATURAL);
        }
    }
}

fn open_path(hwnd: HWND, path: &std::path::Path) {
    let p = wide(&path.to_string_lossy());
    unsafe {
        ShellExecuteW(Some(hwnd), w!("open"), PCWSTR(p.as_ptr()), PCWSTR::null(), PCWSTR::null(), SW_SHOWNORMAL);
    }
}

fn message_box(hwnd: HWND, text: &str) {
    let t = wide(text);
    unsafe {
        MessageBoxW(Some(hwnd), PCWSTR(t.as_ptr()), w!("Tyg"), MB_OK | MB_ICONWARNING);
    }
}

// Runs a picked command; the menu itself ran with the app unborrowed
fn run_command(hwnd: HWND, cmd: MenuCommand) {
    match cmd {
        MenuCommand::Exit => unsafe {
            let _ = DestroyWindow(hwnd);
        },
        MenuCommand::SwitchToCSharp => match lifecycle::spawn_csharp_tyg() {
            // The C# Tyg waits for this process (--after) before taking the mutex
            Ok(()) => unsafe {
                let _ = DestroyWindow(hwnd);
            },
            Err(e) => message_box(hwnd, &format!("{}\n{e}", Lang::t("Kembali ke Tyg (C#)"))),
        },
        _ => {
            with_app(|app| match cmd {
                MenuCommand::OpenSettingsIni => {
                    if !app.settings.file_path().exists() {
                        let _ = app.settings.save();
                    }
                    open_path(hwnd, app.settings.file_path());
                }
                MenuCommand::OpenDataFolder => open_path(hwnd, app.settings.dir()),
                MenuCommand::RestoreTaskbar => {
                    TaskbarController::new().restore_all(&mut app.settings);
                    if !lifecycle::dry_mode() {
                        TaskbarController::show_all();
                    }
                }
                other => {
                    if apply_toggle(other, &mut app.settings) {
                        app.relayout();
                    }
                }
            });
        }
    }
}

fn open_menu(hwnd: HWND) {
    let Some(entries) = with_app(|app| build_menu(&app.settings)) else { return };
    if let Some(cmd) = show_menu(hwnd, &entries) {
        run_command(hwnd, cmd);
    }
}

fn shutdown() {
    // Tray icon and watcher go first: the session may end right after this
    APP.with(|cell| {
        if let Ok(mut slot) = cell.try_borrow_mut() {
            slot.take();
        }
    });
}

extern "system" fn wndproc(hwnd: HWND, msg: u32, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
    let after = match msg {
        WM_TIMER => {
            let now = Instant::now();
            with_app(|app| match wparam.0 {
                TIMER_FRAME => app.paint(now),
                _ => app.tick(now),
            });
            return LRESULT(0);
        }
        WM_APP_SETTINGS => {
            with_app(|app| app.on_settings_changed());
            return LRESULT(0);
        }
        WM_APP_TRAY => match (lparam.0 as u32) & 0xffff {
            WM_CONTEXTMENU | WM_RBUTTONUP | WM_LBUTTONUP | NIN_SELECT | NIN_KEYSELECT => After::Menu,
            _ => After::Nothing,
        },
        WM_RBUTTONUP => After::Menu,
        WM_DPICHANGED | WM_DISPLAYCHANGE | WM_SETTINGCHANGE => {
            with_app(|app| {
                app.read_prefs();
                app.relayout();
            });
            return unsafe { DefWindowProcW(hwnd, msg, wparam, lparam) };
        }
        WM_QUERYENDSESSION => return LRESULT(1),
        WM_ENDSESSION => {
            if wparam.0 != 0 {
                shutdown();
            }
            return LRESULT(0);
        }
        WM_CLOSE => {
            unsafe {
                let _ = DestroyWindow(hwnd);
            }
            return LRESULT(0);
        }
        WM_DESTROY => {
            unsafe { PostQuitMessage(0) };
            return LRESULT(0);
        }
        _ => {
            let created = with_app(|app| app.taskbar_created).unwrap_or(0);
            if created != 0 && msg == created {
                // Explorer restarted: the tray icon is gone
                with_app(|app| {
                    if let Some(t) = app.tray.as_mut() {
                        t.add();
                    }
                });
                return LRESULT(0);
            }
            return unsafe { DefWindowProcW(hwnd, msg, wparam, lparam) };
        }
    };
    if let After::Menu = after {
        open_menu(hwnd);
    }
    LRESULT(0)
}

fn create_window() -> Result<HWND> {
    unsafe {
        let instance = GetModuleHandleW(None)?;
        let class = w!("TygIslandStub");
        let wc = WNDCLASSEXW {
            cbSize: std::mem::size_of::<WNDCLASSEXW>() as u32,
            lpfnWndProc: Some(wndproc),
            hInstance: instance.into(),
            hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(),
            lpszClassName: class,
            ..Default::default()
        };
        RegisterClassExW(&wc);
        let title = wide(ISLAND_TITLE);
        CreateWindowExW(
            WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST,
            class,
            PCWSTR(title.as_ptr()),
            WS_POPUP,
            0,
            0,
            1,
            1,
            None,
            None,
            Some(instance.into()),
            None,
        )
    }
}

// Builds the pill and tray, then pumps messages until Exit, WM_CLOSE or session end
pub fn run(settings: SettingsStore) -> Result<()> {
    let hwnd = create_window()?;
    let engine = D2dEngine::new()?;
    let taskbar_created = unsafe { RegisterWindowMessageW(w!("TaskbarCreated")) };
    let hwnd_raw = hwnd.0 as isize;
    let watcher = SettingsWatcher::start(settings.dir(), move || unsafe {
        let _ = PostMessageW(Some(HWND(hwnd_raw as *mut _)), WM_APP_SETTINGS, WPARAM(0), LPARAM(0));
    });
    if let Err(e) = &watcher {
        trace(settings.dir(), &format!("settings watcher failed: {e}"));
    }
    let watcher = watcher.ok();
    let (monitor, _, scale) = primary_monitor();
    let mut app = App {
        hwnd,
        params: PillParams::read(&settings, scale),
        settings,
        engine,
        surface: DibSurface::new(),
        tray: Some(AppTrayIcon::new(hwnd, WM_APP_TRAY)),
        _watcher: watcher,
        memory: MemoryGuard::new(),
        motion: MotionPrefs::from_values("bawaan", "0", || false),
        monitor,
        bounds: Rect::default(),
        eyes: EyeAnim::new(),
        rng: Rng::seeded(),
        follow: true,
        sense: i32::MIN,
        shown: None,
        clock: String::new(),
        h24: true,
        text: None,
        fullscreen: false,
        fs_checked: None,
        framing: false,
        tick_ms: 0,
        taskbar_created,
    };
    app.read_prefs();
    unsafe {
        let _ = ShowWindow(hwnd, SW_SHOWNOACTIVATE);
    }
    app.relayout();
    app.memory.request_trim(Instant::now());
    APP.with(|cell| *cell.borrow_mut() = Some(app));

    let mut msg = MSG::default();
    unsafe {
        while GetMessageW(&mut msg, None, 0, 0).as_bool() {
            let _ = TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }
    }
    shutdown();
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn eyes_settle_then_blink_wakes_them() {
        let m = MotionPrefs::from_values("bawaan", "0", || false);
        let mut rng = Rng(0x1234_5678_9abc_def1);
        let mut e = EyeAnim::new();
        e.drowsy_checked = Some(Instant::now() + Duration::from_secs(3600));
        let t0 = Instant::now();
        let (f, still) = e.step(t0, None, &m, &mut rng);
        assert_eq!(f.close, 0.0);
        assert!(still, "fresh eyes rest until the first blink");
        let at = e.blink_at.unwrap();
        assert!(at >= t0 + Duration::from_millis(2400) && at <= t0 + Duration::from_secs(6));
        let (f, still) = e.step(at + Duration::from_millis(80), None, &m, &mut rng);
        assert_eq!(f.close, 1.0);
        assert!(!still, "mid-blink keeps frames coming");
    }

    #[test]
    fn eyes_track_the_pointer_and_return() {
        let m = MotionPrefs::from_values("bawaan", "0", || false);
        let mut rng = Rng(7);
        let mut e = EyeAnim::new();
        e.drowsy_checked = Some(Instant::now() + Duration::from_secs(3600));
        let mut t = Instant::now();
        for _ in 0..120 {
            t += Duration::from_millis(16);
            e.step(t, Some((3.0, 0.0)), &m, &mut rng);
        }
        assert!((e.look_x.value() - 3.0).abs() < 0.05, "tracked to the reach");
        assert!(e.gaze_mode == 0);
    }

    fn render(p: &PillParams, eye: Option<EyeFrame>, clock: &str) -> DibSurface {
        let engine = D2dEngine::new().unwrap();
        let (w, h) = p.shell_size();
        let (w, h) = ((w * p.scale).round() as i32, (h * p.scale).round() as i32);
        let mut surface = DibSurface::new();
        surface.ensure(w, h);
        let format = if eye.is_none() {
            let f = unsafe {
                engine.dwrite.CreateTextFormat(w!("Segoe UI"), None, DWRITE_FONT_WEIGHT_SEMI_BOLD, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL, 14.0, w!(""))
            }
            .unwrap();
            unsafe {
                f.SetTextAlignment(DWRITE_TEXT_ALIGNMENT_CENTER).unwrap();
                f.SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_CENTER).unwrap();
            }
            Some(f)
        } else {
            None
        };
        surface.draw(&engine, |rt| draw_pill(rt, w as f32, h as f32, p, eye, clock, format.as_ref())).unwrap();
        surface
    }

    fn top_params(eyes: bool, docked: bool) -> PillParams {
        PillParams { place: Place::Top, inset: 16.0, place_y: 0.22, shift_pct: 0.0, docked, eyes, scale: 1.0 }
    }

    #[test]
    fn pill_renders_black_glass_with_white_eyes() {
        let open = EyeFrame { look_x: 0.0, look_y: 0.0, close: 0.0, lid: 0.0 };
        let s = render(&top_params(true, true), Some(open), "");
        assert_eq!(s.pixel_bgra(40, 17), [255, 255, 255, 255], "left eye");
        assert_eq!(s.pixel_bgra(56, 17), [255, 255, 255, 255], "right eye");
        assert_eq!(s.pixel_bgra(48, 17), [0, 0, 0, 255], "glass between the eyes");
        assert_eq!(s.pixel_bgra(0, 0), [0, 0, 0, 255], "docked: flat top corners");
        assert_eq!(s.pixel_bgra(0, 33)[3], 0, "rounded bottom corner");

        let floating = render(&top_params(true, false), Some(open), "");
        assert_eq!(floating.pixel_bgra(0, 0)[3], 0, "floating pill rounds every corner");

        let shut = render(&top_params(true, true), Some(EyeFrame { close: 1.0, ..open }), "");
        assert_eq!(shut.pixel_bgra(40, 14), [0, 0, 0, 255], "a shut eye folds down");
    }

    #[test]
    fn clock_face_draws_text() {
        let s = render(&top_params(false, true), None, "14.05");
        let lit = (20..92).flat_map(|x| (8..26).map(move |y| (x, y))).filter(|&(x, y)| s.pixel_bgra(x, y)[0] > 128).count();
        assert!(lit > 30, "clock digits are drawn ({lit} lit px)");
    }

    #[test]
    fn rng_stays_in_range() {
        let mut r = Rng(99);
        for _ in 0..1000 {
            let v = r.between(2.5, 6.0);
            assert!((2.5..6.0).contains(&v));
        }
    }
}
