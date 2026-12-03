# Tyg Rust Stage 1 Desktop Shell Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build `tyg-rs.exe` Stage 1 (`rust/` Cargo workspace) delivering Tyg's native Direct2D Desktop Shell (`IslandStub`, `TopBar`, `Dock`, `Start`/`QuickSettings`/`Calendar` popups, macOS Liquid Glass `Alt+Tab`, and Precision Touchpad 3-finger gestures) sharing `%APPDATA%\Tyg\settings.ini` under a `< 25 MB` idle Working Set budget without modifying any C# file in `src/`.

**Architecture:** A standalone x64 Windows Rust binary (`windows` crate v0.58, zero async runtime) driven by a main STA Win32 message loop, a shared `ID2D1Factory1` + `IDWriteFactory` engine presenting either per-pixel premultiplied `UpdateLayeredWindow` bars or `DwmExtendFrameIntoClientArea(-1)` thumbnail/popup surfaces, and three small-stack (`64 KB`) worker threads (`input_thread` for `WH_KEYBOARD_LL` + `RIDEV_INPUTSINK`, `tray_host` for `Shell_TrayWnd`, and a `Condvar`-parked `telemetry` sampler). Offscreen `DIBSection` buffers are dropped immediately when surfaces hide, and Working Set is trimmed 3 seconds after animations settle.

**Tech Stack:** Rust `1.99+` (`2021` edition, `x86_64-pc-windows-msvc`), `windows` crate `0.58` (Win32, Direct2D, DirectWrite, Dwm, Hid, CoreAudio, Pdh, Shell, Cryptography, Devices/Radios), Win32 resource compiler (`embed-resource` / `rc.exe` for `../src/Tyg.ico` + Per-Monitor V2 DPI manifest).

**Spec:** `docs/superpowers/specs/2026-12-03-rust-migration-stage1-shell-design.md`

## Global Constraints

- Do **not** modify, rename, or delete any C# source or test file in `src/`, `tests/`, or `build.cmd`; existing C# build and `.\tests\run.cmd` must remain 100% green.
- Steady-state idle Working Set with `TopBar`, `Dock`, `Alt+Tab`, and `Touchpad` enabled must stay `< 25 MB` (`GetProcessMemoryInfo`).
- Zero external runtime DLL dependencies outside standard Windows 10/11 system libraries; no `tokio`, WebView2, Tauri, wgpu, or GTK.
- Release profile in `rust/Cargo.toml`: `opt-level = "s"`, `lto = "thin"`, `codegen-units = 1`, `panic = "unwind"` (required so the panic hook restores the Windows taskbar before exit), `strip = "symbols"`.
- Zero em-dash characters (`U+2014`) in any source comment, UI string, doc, commit, or test.
- Do **not** write or sync `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\Tyg` from `tyg-rs.exe` during Stage 1.
- Respect `TYG_DIR` (isolates data dir + hashes mutex to `Local\TygIsland-<hash>`) and `TYG_DOCK_DRY=1` (skips `Taskbar` hide, `SHAppBarMessage`, `TrayHost`, `WH_KEYBOARD_LL`, and `RIDEV_INPUTSINK` so tests run safely alongside a live `Tyg.exe`).

## Review Focus

1. **Notepad UTF-8 BOM & Self-Write Reload Loop on `settings.ini`:** Saving `settings.ini` externally in Windows Notepad prepends UTF-8 BOM (`EF BB BF`) on line 1, while internal `SettingsStore::save()` triggers `ReadDirectoryChangesW`; BOM must be stripped before parsing the first key, and self-writes must be stamped so the file watcher does not double-fire layout rebuilds (pinned in Task 1).
2. **`--takeover` Hitting `Tyg Dock` or `Bar atas` Instead of `Island`:** C# `DockWindow` (`"Tyg Dock"`) and `TopBar` (`"Bar atas"`) reject external `WM_CLOSE` in `OnFormClosing`; `--takeover` must match exact top-level `WS_POPUP` title `"Tyg"` so C# `Island` runs `OnFormClosed` and restores the taskbar cleanly before exiting (pinned in Task 2).
3. **Premultiplied Alpha Halos vs Straight Alpha in `UpdateLayeredWindow`:** `ULW_ALPHA` requires premultiplied `PBGRA` bytes (`B, G, R <= A`); straight-alpha pixels cause glowing white fringes on glass borders and must be verified at the pixel buffer level (pinned in Task 3).
4. **64-bit Pointer Offset Corruption in `Shell_TrayWnd` `WM_COPYDATA`:** Windows sends 32-bit `HWND` handles (`u32` at fixed offset, `964`-byte `SHELLTRAYDATA` with `0x34753423` signature) inside `WM_COPYDATA` even on 64-bit Windows, plus `TaskbarCreated` broadcasts echo back to the sender; struct offsets and the `3s` `JustBroadcast` suppression window must be exact (pinned in Task 5).
5. **Teardown Order of `TopBar` Before `Dock` & Fullscreen Z-Order Yield:** Unregistering `Dock` AppBar before `TopBar` scrambles restored window coordinates, and keeping `WS_EX_TOPMOST` over a fullscreen game/video (`ABN_FULLSCREENAPP`) blocks the top/bottom edges; teardown order and fullscreen yield must be deterministic (pinned in Task 7).

---

## Planned File Structure (`rust/`)

- `rust/Cargo.toml` - Crate metadata, `windows` features, and lean release profile (`panic = "unwind"`).
- `rust/build.rs` + `rust/tyg.rc` + `rust/tyg.manifest` - Embeds `../src/Tyg.ico` and Per-Monitor V2 DPI manifest.
- `build-rust.cmd` + `.gitignore` - Root build wrapper producing `rust\target\release\tyg-rs.exe` and ignoring `/rust/target/`.
- `rust/src/main.rs` - Entry point, CLI router (`--restore`, `--after <pid>`, `--takeover`), DPI init, panic hook, STA message loop, and ordered shutdown (`TopBar` -> `Dock` -> `AltTab` -> `Input` -> `Taskbar::restore_all`).
- `rust/src/config.rs` - Case-insensitive `SettingsStore` (`settings.ini` parser/writer, `"1"`/`"0"` bools, `desk.prev` base64 snapshot, DPAPI `protect`/`unprotect`, `ReadDirectoryChangesW` watcher with self-write suppression).
- `rust/src/lang.rs` - Indonesian/English string lookup (`Lang::t`, `Lang::f`) for all Stage 1 UI strings.
- `rust/src/lifecycle.rs` - Named mutex (`Local\TygIsland` / `TYG_DIR` variant), `--takeover` exact `"Tyg"` window closer, `--after <pid>` waiter, and `spawn_csharp_tyg()` (`Tyg.exe --after <current_pid>`).
- `rust/src/taskbar.rs` - `TaskbarController` (`ABS_AUTOHIDE`, `SW_HIDE` on `Shell_TrayWnd` & `Shell_SecondaryTrayWnd`, `EVENT_OBJECT_SHOW` hook, `restore_all()`).
- `rust/src/memory.rs` - `MemoryGuard` (`GetProcessMemoryInfo` Working Set / Private Bytes reader + 3s idle `SetProcessWorkingSetSize` trimmer).
- `rust/src/anim.rs` - `Spring` critically/under-damped integrator and Windows `SPI_GETCLIENTAREAANIMATION` reduced-motion query.
- `rust/src/gfx.rs` - `D2dEngine` (`ID2D1Factory1`, `IDWriteFactory`), `DibSurface` (`CreateDIBSection` premultiplied `PBGRA`, zero-retention `drop_pixels()`), and `PresentMode` (`LayeredAlpha` vs `DwmFrame`).
- `rust/src/frost.rs` - `WallpaperTint` (`1/8`-scale blurred wallpaper cache `< 130 KB` refreshed on `WM_SETTINGCHANGE`).
- `rust/src/tray_icon.rs` - Own `Shell_NotifyIconW` tray icon and shared Win32 context menu builder.
- `rust/src/island_stub.rs` - Standalone compact `IslandStub` pill (`place` modes, fullscreen hide, eyes/clock, context menu).
- `rust/src/app_watch.rs` - Open window enumeration, `SortSwitchOrder` MRU, grouping key/name resolver, and `HICON` -> premultiplied BGRA icon cache.
- `rust/src/shell.rs` - Foreground window actions (activate, minimize, maximize/restore, snap left/right, always-on-top, terminal `Ctrl+Shift+C/V` check, `ToggleDesktop`, `SHEmptyRecycleBinW`).
- `rust/src/tray_host.rs` - `64 KB`-stack `Shell_TrayWnd` `WM_COPYDATA` notification icon relay (`SHELLTRAYDATA` packed parser + `JustBroadcast` guard).
- `rust/src/telemetry.rs` - `Condvar`-parked `2s` sampler for CPU %, RAM used/total GB, PDH 3D GPU %, RTSS FPS / display Hz, fixed disk drives, network Up/Down B/s, and battery %.
- `rust/src/topbar.rs` - `TopBar` surface (`ABE_TOP` AppBar, `bar.hide`, center Island notch gap, eye menu, macOS window dots, app shortcut menus, tray icons, overflow-guarded telemetry, Quick/Start/Calendar triggers).
- `rust/src/dock.rs` + `rust/src/dock_card.rs` - `Dock` bar (`float`/`full`, wave magnification, `never`/`auto`/`smart` hide, `ABE_BOTTOM` AppBar, pins, WASAPI per-app scroll volume, Downloads stack, Trash, Stage 1 widgets) and `DwmRegisterThumbnail` hover preview card.
- `rust/src/popups/mod.rs`, `start.rs`, `quick.rs`, `calendar.rs` - Focusable `DwmFrame` sheets for Tyg Start, Quick Settings, and Calendar.
- `rust/src/input_thread.rs` + `rust/src/alttab.rs` - `64 KB`-stack `WH_KEYBOARD_LL` (`AltTabKey` + `StartKey` `MINE` tag) + `RIDEV_INPUTSINK` (`TouchpadTracker` 3-finger gestures) and `AltTabCard` (`win`/`app` grouping, up to 6 live DWM preview cards).

---

### Task 1: Workspace Scaffold, `settings.ini` Store, DPAPI & `Lang`

**Files:**
- Create: `rust/Cargo.toml`, `rust/build.rs`, `rust/tyg.rc`, `rust/tyg.manifest`, `build-rust.cmd`
- Create: `rust/src/main.rs`, `rust/src/lib.rs`, `rust/src/config.rs`, `rust/src/lang.rs`
- Modify: `.gitignore:1-6`

**Interfaces:**
- Produces:
  - `config::SettingsStore::load() -> Self`, `load_from(dir: &Path) -> Self`
  - `SettingsStore::get(&self, key: &str, fallback: &str) -> String`, `get_bool(&self, key: &str, fallback: bool) -> bool`, `get_int(&self, key: &str, fallback: i32) -> i32`, `has(&self, key: &str) -> bool`
  - `SettingsStore::set_str(&mut self, key: &str, val: &str)`, `set_bool(&mut self, key: &str, val: bool)`, `remove(&mut self, key: &str)`, `save(&self) -> io::Result<()>`
  - `SettingsStore::set_desk_mode(&mut self, bar: bool)` (writes/restores `desk.prev` base64 of `dockbar.on`, `dockbar.replace`, `place`, `dock` with `\u{0001}` sentinel matching `src/TopBar.cs:29-64`)
  - `SettingsStore::should_reload_on_fs_event(&self) -> bool` (suppresses reload when file mtime/hash matches last `save()`)
  - `config::dpapi_protect(plain: &[u8]) -> io::Result<Vec<u8>>`, `config::dpapi_unprotect(cipher: &[u8]) -> io::Result<Vec<u8>>`
  - `lang::Lang::set_english(en: bool)`, `lang::Lang::t(id: &str) -> &'static str`

- [ ] **Step 1: Scaffold `rust/Cargo.toml`, `build.rs`, `.gitignore`, and failing unit tests in `rust/src/config.rs` and `rust/src/lang.rs`**

```rust
#[test]
fn parses_utf8_bom_case_insensitive_bools_and_desk_prev_roundtrip() {
    let tmp = std::env::temp_dir().join(format!("tyg_rs_t1_{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&tmp);
    std::fs::create_dir_all(&tmp).unwrap();
    std::fs::write(tmp.join("settings.ini"), "\u{feff}Accent=#4C8DFF\r\ndockbar.on=true\r\nbar.menus=0\r\n").unwrap();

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
    assert!(!s.should_reload_on_fs_event(), "self-save must not trigger watcher reload");
    std::fs::write(tmp.join("settings.ini"), "desk=bar\r\n").unwrap();
    assert!(s.should_reload_on_fs_event(), "external edit must trigger watcher reload");

    let enc = dpapi_protect(b"gsk_secret_123").unwrap();
    assert_eq!(dpapi_unprotect(&enc).unwrap(), b"gsk_secret_123");
    let _ = std::fs::remove_dir_all(&tmp);
}
```

- [ ] **Step 2: Run `cargo test` to verify compilation/assertion failure**

Run: `cargo test --manifest-path rust/Cargo.toml`
Expected: FAIL (unimplemented `SettingsStore` / `dpapi_protect` / `Lang`).

- [ ] **Step 3: Implement `config.rs`, `lang.rs`, `build.rs` (`../src/Tyg.ico` + Per-Monitor V2 manifest), and `build-rust.cmd`**

Strip leading `\u{feff}` on line 1, store keys sorted A-Z case-insensitively, encode bools as `"1"` / `"0"`, write via temp-file + `MoveFileExW(MOVEFILE_REPLACE_EXISTING)`, record `(len, fnv1a64_hash)` on `save()` to filter self-triggered `ReadDirectoryChangesW` notifications, and call `CryptProtectData` / `CryptUnprotectData` (`CRYPTPROTECT_UI_FORBIDDEN`) in `dpapi_*`.

- [ ] **Step 4: Verify `cargo test`, release build, and existing C# test suite**

Run: `cargo test --manifest-path rust/Cargo.toml; cmd /c ".\build-rust.cmd"`
Expected: PASS (`0` warnings, `rust\target\release\tyg-rs.exe` produced).

- [ ] **Step 5: Commit**

```powershell
git add .gitignore build-rust.cmd rust/
git commit -m "feat(rust): scaffold Cargo workspace, settings.ini store, DPAPI, and Lang"
```

---

### Task 2: Single-Instance Mutex, `--takeover` / `--after` / `--restore`, Taskbar Guardian & Memory Trimmer

**Files:**
- Create: `rust/src/lifecycle.rs`, `rust/src/taskbar.rs`, `rust/src/memory.rs`
- Modify: `rust/src/lib.rs`, `rust/src/main.rs`

**Interfaces:**
- Consumes: `SettingsStore`
- Produces:
  - `lifecycle::mutex_name(test_dir: Option<&Path>) -> String`
  - `lifecycle::is_takeover_target_window(title: &str, style: u32, is_popup: bool) -> bool` (true **only** when `is_popup && title == "Tyg"`, rejecting `"Tyg Dock"` and `"Bar atas"`)
  - `lifecycle::acquire_instance(takeover: bool, after_pid: Option<u32>, test_dir: Option<&Path>) -> Option<InstanceGuard>`
  - `lifecycle::spawn_csharp_tyg() -> io::Result<()>` (spawns sibling `..\Tyg.exe` or `.\Tyg.exe` with `--after <current_pid>`)
  - `taskbar::TaskbarController::{hide_and_watch, rehide_if_showing, restore_all}` + panic hook registration
  - `memory::MemoryGuard::{working_set_mb() -> f64, private_mb() -> f64, on_activity(&mut self), poll_idle_trim(&mut self, now: Instant) -> bool}`

- [ ] **Step 1: Write failing tests for `is_takeover_target_window`, `mutex_name` isolation, and `MemoryGuard` rest timing**

```rust
#[test]
fn takeover_matches_only_main_island_window_not_dock_or_topbar() {
    assert!(is_takeover_target_window("Tyg", 0x8000_0000, true));
    assert!(!is_takeover_target_window("Tyg Dock", 0x8000_0000, true));
    assert!(!is_takeover_target_window("Bar atas", 0x8000_0000, true));
    assert!(!is_takeover_target_window("Top bar", 0x8000_0000, true));
    assert!(!is_takeover_target_window("Tyg", 0x00CF_0000, false));
}

#[test]
fn memory_guard_waits_3s_after_last_activity_and_reads_live_counters() {
    assert!(MemoryGuard::working_set_mb() > 0.5);
    let t0 = Instant::now();
    let mut mg = MemoryGuard::new();
    mg.request_trim(t0);
    assert!(!mg.poll_idle_trim(t0 + Duration::from_millis(2500)));
    mg.on_activity(t0 + Duration::from_millis(2000));
    assert!(!mg.poll_idle_trim(t0 + Duration::from_millis(4500)));
    assert!(mg.poll_idle_trim(t0 + Duration::from_millis(5100)));
}
```

- [ ] **Step 2: Run `cargo test` to verify failure**

Run: `cargo test --manifest-path rust/Cargo.toml`
Expected: FAIL.

- [ ] **Step 3: Implement `lifecycle.rs`, `taskbar.rs`, `memory.rs`, and wire `--restore`, `--after`, `--takeover`, and panic hook in `main.rs`**

In `taskbar.rs`, mirror `src/Taskbar.cs`: save the original state in the shared keys `dockbar.taskbar.state` + `dockbar.taskbar.hidden` (same keys as C#, so either binary can restore) before setting `ABS_AUTOHIDE`, hide `Shell_TrayWnd` and `Shell_SecondaryTrayWnd` via `ShowWindow(SW_HIDE)`, hook `EVENT_OBJECT_SHOW` (`0x8002`) when `!dry_mode()`, and restore both `ABS_AUTOHIDE` state and `SW_SHOWNA` in `restore_all()`. Never touch `HKCU\...\Run\Tyg`.

- [ ] **Step 4: Run `cargo test` to verify all tests pass**

Run: `cargo test --manifest-path rust/Cargo.toml`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add rust/src/
git commit -m "feat(rust): add instance takeover mutex, taskbar guardian, and idle RAM trimmer"
```

---

### Task 3: Direct2D + DirectWrite Dual-Mode Renderer, Springs & Wallpaper Glass Tint

**Files:**
- Create: `rust/src/anim.rs`, `rust/src/gfx.rs`, `rust/src/frost.rs`
- Modify: `rust/src/lib.rs`

**Interfaces:**
- Produces:
  - `anim::Spring::{new(freq: f32, damp: f32, initial: f32) -> Self, set_target(&mut self, t: f32), snap(&mut self, v: f32), step(&mut self, dt: f32, reduced: bool) -> bool, value(&self) -> f32}`
  - `gfx::PresentMode::{LayeredAlpha, DwmFrame}`
  - `gfx::D2dEngine::new() -> windows::core::Result<Self>` (`ID2D1Factory1`, `IDWriteFactory`, reusable `ID2D1DCRenderTarget` configured with `DXGI_FORMAT_B8G8R8A8_UNORM` + `D2D1_ALPHA_MODE_PREMULTIPLIED`)
  - `gfx::DibSurface::{ensure(&mut self, w: i32, h: i32), drop_pixels(&mut self), draw<F>(&mut self, engine: &D2dEngine, f: F), present(&self, hwnd: HWND, x: i32, y: i32, alpha: u8, mode: PresentMode)}`
  - `frost::WallpaperTint::{refresh_if_needed(&mut self, force: bool), sample_bar_color(&self, norm_y: f32, dark: bool) -> [f32; 4]}` (`<= 240x135` blurred RGBA buffer `< 130 KB`)

- [ ] **Step 1: Write failing tests for `Spring` convergence, `DibSurface` premultiplied alpha + `drop_pixels()`, and `WallpaperTint` memory cap**

```rust
#[test]
fn dib_surface_renders_premultiplied_alpha_and_releases_buffer_on_hide() {
    let eng = D2dEngine::new().unwrap();
    let mut surf = DibSurface::new();
    surf.ensure(120, 40);
    assert_eq!(surf.allocated_bytes(), 120 * 40 * 4);
    surf.draw(&eng, |rt| {
        // 50% alpha white fill -> premultiplied B,G,R must be ~128 (<= A), never 255!
        gfx::clear_rgba(rt, 1.0, 1.0, 1.0, 0.5);
    }).unwrap();
    let px = surf.pixel_bgra(60, 20);
    assert!(px[3] >= 126 && px[3] <= 129, "alpha={}", px[3]);
    assert!(px[0] <= px[3] && px[1] <= px[3] && px[2] <= px[3], "must be premultiplied: {:?}", px);

    surf.drop_pixels();
    assert_eq!(surf.allocated_bytes(), 0);
}

#[test]
fn wallpaper_tint_buffer_stays_under_130kb() {
    let mut wt = WallpaperTint::new();
    wt.refresh_if_needed(true);
    assert!(wt.buffer_bytes() <= 130 * 1024);
}
```

- [ ] **Step 2: Run `cargo test` to verify failure**

Run: `cargo test --manifest-path rust/Cargo.toml`
Expected: FAIL.

- [ ] **Step 3: Implement `anim.rs`, `gfx.rs`, and `frost.rs`**

Bind `ID2D1DCRenderTarget` to `DibSurface`'s memory `HDC` only during `draw()`, call `UpdateLayeredWindow` (`ULW_ALPHA`) for `PresentMode::LayeredAlpha`, and call `DwmExtendFrameIntoClientArea` (`MARGINS { -1, -1, -1, -1 }`) + `BitBlt` for `PresentMode::DwmFrame`.

- [ ] **Step 4: Run `cargo test` to verify pass**

Run: `cargo test --manifest-path rust/Cargo.toml`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add rust/src/
git commit -m "feat(rust): implement Direct2D premultiplied surface engine, springs, and wallpaper tint"
```

---

### Task 4: System Tray Icon, Shared Context Menu & Standalone Compact `IslandStub`

**Files:**
- Create: `rust/src/tray_icon.rs`, `rust/src/island_stub.rs`
- Modify: `rust/src/lib.rs`, `rust/src/main.rs`

**Interfaces:**
- Consumes: `SettingsStore`, `Lang`, `D2dEngine`, `DibSurface`, `Spring`, `lifecycle::spawn_csharp_tyg`
- Produces:
  - `island_stub::compute_pill_bounds(mon: Rect, work: Rect, place: &str, inset: i32, place_y_pct: i32, dpi_scale: f32, bar_mode: bool) -> Rect`
  - `island_stub::IslandStub` (`HWND` with `Text = "Tyg"`, eye blink & cursor gaze, optional compact clock, fullscreen auto-hide, `WM_DPICHANGED`/`WM_DISPLAYCHANGE` relayout)
  - `tray_icon::AppTrayIcon` + `MenuCommand` (`ToggleDeskBar`, `ToggleBarHide`, `ToggleBarWinBtns`, `ToggleBarMenus`, `OpenSettingsIni`, `SwitchToCSharp`, `RestoreTaskbar`, `Exit`)

- [ ] **Step 1: Write failing layout tests for all 5 `place` modes (`top`, `top-left`, `top-right`, `left`, `right`) and `Bar atas` center notch alignment**

```rust
#[test]
fn compute_pill_bounds_handles_all_five_places_and_bar_notch_override() {
    let mon = Rect::new(0, 0, 1920, 1080);
    let top = compute_pill_bounds(mon, mon, "top", 16, 22, 1.0, false);
    assert_eq!((top.left + top.right) / 2, 960);
    assert_eq!(top.top, 0);

    let left = compute_pill_bounds(mon, mon, "left", 16, 25, 1.0, false);
    assert_eq!(left.left, 0);
    assert!(left.height() > left.width(), "side mode stands vertically");

    let forced_bar = compute_pill_bounds(mon, mon, "left", 16, 25, 1.0, true);
    assert_eq!((forced_bar.left + forced_bar.right) / 2, 960, "Bar atas centers notch at top");
}
```

- [ ] **Step 2: Run `cargo test` to verify failure**

Run: `cargo test --manifest-path rust/Cargo.toml`
Expected: FAIL.

- [ ] **Step 3: Implement `tray_icon.rs` and `island_stub.rs` and wire into `main.rs` message loop**

Ensure `IslandStub`'s window title is exact `"Tyg"` (so a second `--takeover` instance cleanly closes it too), and wire `"Pengaturan Tyg"` -> `ShellExecuteW("open", settings.file_path)` and `"Kembali ke Tyg (C#)"` -> `spawn_csharp_tyg()` + graceful exit.

- [ ] **Step 4: Run `cargo test` and build `tyg-rs.exe`**

Run: `cargo test --manifest-path rust/Cargo.toml; cmd /c ".\build-rust.cmd"`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add rust/src/
git commit -m "feat(rust): add system tray icon, shell menu, and standalone compact IslandStub"
```

---

### Task 5: Window Watcher (`AppWatch`), Shell Actions (`DockShell`) & `TrayHost` Notification Relay

**Files:**
- Create: `rust/src/app_watch.rs`, `rust/src/shell.rs`, `rust/src/tray_host.rs`
- Modify: `rust/src/lib.rs`

**Interfaces:**
- Produces:
  - `app_watch::WinEntry` (`hwnd`, `exe`, `app_key`, `app_name`, `title`, `minimized`, `used_seq`, `seen_seq`)
  - `app_watch::AppWatch::{rescan(&mut self, fg: HWND), sort_switch_order(list: &mut [WinEntry], fg: HWND), icon_bgra(&mut self, key: &str, exe: &str, hwnd: HWND, px: i32) -> Option<Arc<IconBitmap>>}`
  - `shell::{activate_or_minimize, close_window, minimize_window, toggle_maximize, snap_window, toggle_topmost, is_terminal_exe, send_app_shortcut, toggle_desktop, empty_recycle_bin}`
  - `tray_host::parse_shell_tray_packet(dw_data: usize, buf: &[u8]) -> Option<ParsedTrayPacket>` (parses 32-bit `SHELLTRAYDATA` signature `0x34753423`)
  - `tray_host::TrayHost::{start(anchor: Rect) -> Self, stop(&mut self), set_area(&self, area: Rect), snapshot(&self) -> Vec<TrayIconItem>, just_broadcast(&self) -> bool}`

- [ ] **Step 1: Write failing tests for `sort_switch_order`, `is_terminal_exe`, and 64-bit-safe `parse_shell_tray_packet` + `JustBroadcast`**

```rust
#[test]
fn shell_tray_packet_parses_32bit_hwnd_layout_and_guards_broadcast_echo() {
    let mut pkt = vec![0u8; 964];
    pkt[0..4].copy_from_slice(&0x3475_3423u32.to_le_bytes());
    pkt[4..8].copy_from_slice(&0u32.to_le_bytes()); // NIM_ADD
    pkt[8..12].copy_from_slice(&956u32.to_le_bytes()); // cbSize
    pkt[12..16].copy_from_slice(&0x0012_3456u32.to_le_bytes()); // 32-bit HWND
    pkt[16..20].copy_from_slice(&42u32.to_le_bytes()); // uID
    pkt[20..24].copy_from_slice(&0x07u32.to_le_bytes()); // NIF_MESSAGE|ICON|TIP
    pkt[24..28].copy_from_slice(&0x8001u32.to_le_bytes()); // uCallbackMessage

    let parsed = parse_shell_tray_packet(1, &pkt).expect("valid tray packet");
    assert_eq!(parsed.nim_cmd, 0);
    assert_eq!(parsed.hwnd_u32, 0x0012_3456);
    assert_eq!(parsed.uid, 42);
    assert_eq!(parsed.callback_msg, 0x8001);
}

#[test]
fn app_watch_sorts_foreground_first_then_mru_keeping_multi_window_apps_distinct() {
    let mut wins = vec![
        WinEntry::mock(101, "chrome.exe", "GitHub", 10, 1),
        WinEntry::mock(102, "chrome.exe", "Docs", 30, 2),
        WinEntry::mock(103, "wt.exe", "PowerShell", 20, 3),
    ];
    AppWatch::sort_switch_order(&mut wins, 102 as HWND);
    assert_eq!([wins[0].hwnd as usize, wins[1].hwnd as usize, wins[2].hwnd as usize], [102, 103, 101]);
    assert!(shell::is_terminal_exe("C:\\Windows\\System32\\cmd.exe"));
    assert!(shell::is_terminal_exe("wt.exe"));
    assert!(!shell::is_terminal_exe("notepad.exe"));
}
```

- [ ] **Step 2: Run `cargo test` to verify failure**

Run: `cargo test --manifest-path rust/Cargo.toml`
Expected: FAIL.

- [ ] **Step 3: Implement `app_watch.rs`, `shell.rs`, and `tray_host.rs` (`64 KB` stack thread via `std::thread::Builder::new().stack_size(64 * 1024)`)**

Filter out cloaked (`DWMWA_CLOAKED`), tool (`WS_EX_TOOLWINDOW`), invisible, and own-process windows in `AppWatch::rescan`. In `TrayHost`, record `sent_utc` before `HWND_BROADCAST` `TaskbarCreated` so `just_broadcast()` suppresses self-echoes for `3s`.

- [ ] **Step 4: Run `cargo test` to verify pass**

Run: `cargo test --manifest-path rust/Cargo.toml`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add rust/src/
git commit -m "feat(rust): add AppWatch MRU scanner, shell window verbs, and 64KB TrayHost relay"
```

---

### Task 6: Condvar-Parked Telemetry Sampler (`CPU/RAM`, `GPU PDH`, `FPS RTSS/Hz`, `Disk`, `Net`, `Battery`)

**Files:**
- Create: `rust/src/telemetry.rs`
- Modify: `rust/src/lib.rs`

**Interfaces:**
- Produces:
  - `telemetry::TelemetryFlags` (`system: bool, gpu: bool, fps: bool, disk: bool, net: bool, battery: bool`)
  - `telemetry::TelemetrySnapshot` (`cpu_pct`, `ram_pct`, `ram_used_gb`, `ram_total_gb`, `gpu_pct`, `rtss_fps`, `rtss_frame_ms`, `display_hz`, `net_down_bps`, `net_up_bps`, `disks: Vec<DiskReading>`, `battery_pct`, `charging`)
  - `telemetry::parse_rtss_slot(buf: &[u8], now_tick_ms: u32) -> Option<(i32, f32)>`
  - `telemetry::format_ram_pair(used_gb: f64, total_gb: f64, compact: bool) -> String`
  - `telemetry::TelemetrySampler::{new() -> Self, set_flags(&self, flags: TelemetryFlags), latest(&self) -> TelemetrySnapshot, stop(&mut self)}`

- [ ] **Step 1: Write failing tests for `format_ram_pair`, `parse_rtss_slot` (live vs expired), and `TelemetryFlags::any()`**

```rust
#[test]
fn telemetry_formats_ram_and_validates_rtss_shared_memory_slot() {
    assert_eq!(format_ram_pair(14.12, 16.0, true), "14.1/16G");
    assert_eq!(format_ram_pair(7.96, 16.0, false), "8.0 / 16 GB");

    let mut fake = vec![0u8; 560];
    fake[0..4].copy_from_slice(b"RTSS");
    fake[4..8].copy_from_slice(&0x0002_0000u32.to_le_bytes());
    fake[8..12].copy_from_slice(&288u32.to_le_bytes()); // dwAppEntrySize
    fake[12..16].copy_from_slice(&256u32.to_le_bytes()); // dwAppArrOffset
    fake[16..20].copy_from_slice(&1u32.to_le_bytes());   // dwAppArrSize
    // Slot 0: pid=1234, time0=1000, time1=2000, frames=120 -> 120 FPS
    fake[256..260].copy_from_slice(&1234u32.to_le_bytes());
    fake[256 + 268..256 + 272].copy_from_slice(&1000u32.to_le_bytes());
    fake[256 + 272..256 + 276].copy_from_slice(&2000u32.to_le_bytes());
    fake[256 + 276..256 + 280].copy_from_slice(&120u32.to_le_bytes());

    let (fps, ms) = parse_rtss_slot(&fake, 2500).expect("active RTSS slot");
    assert_eq!(fps, 120);
    assert!((ms - 8.333).abs() < 0.1);
    assert!(parse_rtss_slot(&fake, 6000).is_none(), "expired slot (>2.5s old) rejected");
}
```

- [ ] **Step 2: Run `cargo test` to verify failure**

Run: `cargo test --manifest-path rust/Cargo.toml`
Expected: FAIL.

- [ ] **Step 3: Implement `telemetry.rs`**

Park the `64 KB`-stack worker thread on a `Condvar` with `0` wakeups whenever `!flags.any()`. Sample disks once per 60s and CPU/RAM/GPU/FPS/Net/Battery every `2s` only for enabled flags.

- [ ] **Step 4: Run `cargo test` to verify pass**

Run: `cargo test --manifest-path rust/Cargo.toml`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add rust/src/
git commit -m "feat(rust): add Condvar-parked system, PDH GPU, RTSS FPS, disk, net, and battery telemetry"
```

---

### Task 7: Bar Atas (`TopBar`) Surface, AppBar Reservation & Overflow-Guarded Layout

**Files:**
- Create: `rust/src/topbar.rs`
- Modify: `rust/src/lib.rs`, `rust/src/main.rs`

**Interfaces:**
- Consumes: `SettingsStore`, `Lang`, `D2dEngine`, `DibSurface`, `WallpaperTint`, `AppWatch`, `TrayHost`, `TelemetrySnapshot`, `shell`
- Produces:
  - `topbar::layout_bar_items(width_px: i32, notch_rect: Rect, cfg: &TopBarConfig, snap: &TelemetrySnapshot, tray_count: usize) -> TopBarLayout` (leaves center notch gap for `IslandStub`, hides overflow telemetry items before colliding with `notch_rect.right + 12`)
  - `topbar::TopBarWindow` (`ABE_TOP` `SHAppBarMessage` reservation when `!bar_hide && !dry`, `ABN_FULLSCREENAPP` z-order yield, top-edge hover reveal when `bar_hide`, 1-click macOS dots, `Berkas`..`Bantuan` menus, right status actions, deterministic `shutdown()` releasing `ABM_REMOVE` **before** `Dock`)

- [ ] **Step 1: Write failing layout tests for `TopBar` (`bar.winbtns`, `bar.menus`, center notch gap, right-to-left telemetry overflow guard, and shutdown order)**

```rust
#[test]
fn topbar_layout_respects_flags_notch_gap_and_telemetry_overflow_guard() {
    let notch = Rect::new(860, 0, 1060, 32);
    let mut cfg = TopBarConfig { win_btns: true, menus: true, disk: true, net: true, system: true, gpu: true, fps: true };
    let wide = layout_bar_items(1920, notch, &cfg, &TelemetrySnapshot::sample(), 4);
    assert_eq!(wide.win_dots.len(), 3);
    assert_eq!(wide.app_menus.len(), 5);
    assert!(wide.left_cluster_right <= notch.left - 8);
    assert!(wide.right_cluster_left >= notch.right + 8);

    let narrow_notch = Rect::new(520, 0, 760, 32);
    let tight = layout_bar_items(1280, narrow_notch, &cfg, &TelemetrySnapshot::sample(), 6);
    assert!(tight.right_cluster_left >= narrow_notch.right + 8, "overflow telemetry must drop before overlapping notch");

    cfg.win_btns = false;
    cfg.menus = false;
    let minimal = layout_bar_items(1920, notch, &cfg, &TelemetrySnapshot::sample(), 2);
    assert!(minimal.win_dots.is_empty() && minimal.app_menus.is_empty());
}
```

- [ ] **Step 2: Run `cargo test` to verify failure**

Run: `cargo test --manifest-path rust/Cargo.toml`
Expected: FAIL.

- [ ] **Step 3: Implement `topbar.rs` and wire `TopBarWindow` into `main.rs` (`TopBar` shuts down strictly before `Dock`)**

Match `src/TopBar.cs`: ignore external `WM_CLOSE` unless `closing == true`, query `ABM_QUERYPOS` before `ABM_SETPOS` (`uEdge = 1`), yield `HWND_BOTTOM` / hide on `ABN_FULLSCREENAPP` (`lParam != 0`) and restore `HWND_TOPMOST` when fullscreen exits, and bind scroll wheel over volume to master WASAPI volume.

- [ ] **Step 4: Run `cargo test` to verify pass**

Run: `cargo test --manifest-path rust/Cargo.toml`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add rust/src/
git commit -m "feat(rust): implement TopBar glass bar, AppBar reservation, menus, and telemetry layout"
```

---

### Task 8: Dock Bar, Wave Magnification, Per-App Audio Mixer & Live DWM Hover Previews

**Files:**
- Create: `rust/src/dock.rs`, `rust/src/dock_card.rs`
- Modify: `rust/src/lib.rs`, `rust/src/main.rs`

**Interfaces:**
- Consumes: `SettingsStore`, `D2dEngine`, `DibSurface`, `WallpaperTint`, `Spring`, `AppWatch`, `TrayHost`, `TelemetrySnapshot`, `shell`
- Produces:
  - `dock::build_dock_slots(settings: &SettingsStore, wins: &[WinEntry]) -> Vec<DockSlot>` (imports/parses `dockbar.pins`, groups running windows, includes `Downloads` & `Trash` per settings, includes Stage 1 widgets `clock`/`battery`/`system`/`gpu`/`fps`/`disk`/`net` when `!top_bar_on || dockbar.topwidgets`, and **omits** deferred Stage 2 `shelf`/`media`/`ai`/`timer`/`weather`/`pray`/`notes` without mutating `settings.ini`)
  - `dock::wave_magnify_scales(count: usize, cursor_x: Option<f32>, centers: &[f32], base_px: f32, max_pct: i32) -> Vec<f32>`
  - `dock::DockWindow` (`float` vs `full`, `never`/`auto`/`smart` hide, `ABE_BOTTOM` reservation, click/Shift+click/Ctrl+Shift+click, WASAPI per-app session volume on wheel, pin drag reorder, file drop, Downloads 10-newest popup, Trash open/empty)
  - `dock_card::DockPreviewCard` (`PresentMode::DwmFrame`, `DwmRegisterThumbnail` live window thumbnails on hover, `drop_pixels()` + `DwmUnregisterThumbnail` on hide)

- [ ] **Step 1: Write failing tests for `build_dock_slots` (Stage 2 widget omission + pin/running merge) and `wave_magnify_scales`**

```rust
#[test]
fn dock_slots_omit_deferred_stage2_items_while_keeping_stage1_widgets_and_pins() {
    let tmp = std::env::temp_dir().join(format!("tyg_rs_t8_{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&tmp);
    std::fs::create_dir_all(&tmp).unwrap();
    let mut s = SettingsStore::load_from(&tmp);
    s.set_str("desk", "biasa");
    s.set_bool("dockbar.on", true);
    s.set_bool("dockbar.shelf", true); // Stage 2 -> must not render dead button
    s.set_bool("dockbar.w.weather", true); // Stage 2 -> omitted
    s.set_bool("dockbar.w.system", true); // Stage 1 -> rendered
    s.set_bool("dockbar.w.battery", true); // Stage 1 -> rendered
    s.set_bool("dockbar.downloads", true);
    s.set_bool("dockbar.trash", true);
    s.set_str("dockbar.pins", "C:\\Windows\\notepad.exe");

    let slots = build_dock_slots(&s, &[]);
    assert!(slots.iter().any(|x| x.kind == SlotKind::Widget("system")));
    assert!(slots.iter().any(|x| x.kind == SlotKind::Widget("battery")));
    assert!(slots.iter().any(|x| x.kind == SlotKind::Downloads));
    assert!(slots.iter().any(|x| x.kind == SlotKind::Trash));
    assert!(!slots.iter().any(|x| x.kind == SlotKind::Shelf));
    assert!(!slots.iter().any(|x| x.kind == SlotKind::Widget("weather")));
    assert!(s.get_bool("dockbar.shelf", false), "settings.ini value preserved untouched");

    let scales = wave_magnify_scales(4, Some(100.0), &[50.0, 100.0, 150.0, 200.0], 44.0, 150);
    assert!((scales[1] - 1.5).abs() < 0.02 && scales[1] > scales[0] && scales[0] > scales[3]);
    let _ = std::fs::remove_dir_all(&tmp);
}
```

- [ ] **Step 2: Run `cargo test` to verify failure**

Run: `cargo test --manifest-path rust/Cargo.toml`
Expected: FAIL.

- [ ] **Step 3: Implement `dock.rs` and `dock_card.rs` and wire into `main.rs`**

Use `PresentMode::LayeredAlpha` for `DockWindow` and `PresentMode::DwmFrame` for `DockPreviewCard`. Release `DockPreviewCard` `DIBSection` and `HTHUMBNAIL` handles immediately upon `hide()`.

- [ ] **Step 4: Run `cargo test` to verify pass**

Run: `cargo test --manifest-path rust/Cargo.toml`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add rust/src/
git commit -m "feat(rust): add Dock bar, wave magnification, per-app volume, and DWM hover previews"
```

---

### Task 9: Focusable Shell Popup Sheets (`StartCard`, `QuickSheet`, `CalendarSheet`)

**Files:**
- Create: `rust/src/popups/mod.rs`, `rust/src/popups/start.rs`, `rust/src/popups/quick.rs`, `rust/src/popups/calendar.rs`
- Modify: `rust/src/lib.rs`, `rust/src/topbar.rs`, `rust/src/dock.rs`, `rust/src/main.rs`

**Interfaces:**
- Consumes: `SettingsStore`, `Lang`, `D2dEngine`, `DibSurface` (`PresentMode::DwmFrame`, focusable without `WS_EX_NOACTIVATE`)
- Produces:
  - `popups::start::{rank_apps_and_files(query: &str, apps: &[StartEntry], usage: &HashMap<String, u32>, root_dirs: &[PathBuf], cancel: &AtomicBool) -> SearchResults, StartCard}`
  - `popups::quick::QuickSheet` (master volume slider + WASAPI output endpoint list, brightness slider via `IOCTL_VIDEO_QUERY_DISPLAY_BRIGHTNESS` / WMI fallback, and 6 tiles: Wi-Fi radio + `ms-settings:network-wifi`, Bluetooth radio + `ms-settings:bluetooth`, WASAPI capture Mic mute, `Senyap` flag, Windows `AppsUseLightTheme`/`SystemUsesLightTheme` toggle, and timed `SetThreadExecutionState` Awake)
  - `popups::calendar::{build_month_grid(year: i32, month: u32) -> [[CalDay; 7]; 6], CalendarSheet}`

- [ ] **Step 1: Write failing tests for `rank_apps_and_files` (word-start priority, `.git`/`node_modules` exclusion, cancellation) and `build_month_grid`**

```rust
#[test]
fn start_search_ranks_word_start_skips_ignored_dirs_and_builds_calendar_grid() {
    let tmp = std::env::temp_dir().join(format!("tyg_rs_t9_{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&tmp);
    std::fs::create_dir_all(tmp.join("notes")).unwrap();
    std::fs::create_dir_all(tmp.join("node_modules/pkg")).unwrap();
    std::fs::write(tmp.join("notes/budget_2026.xlsx"), b"x").unwrap();
    std::fs::write(tmp.join("node_modules/pkg/budget_hidden.js"), b"x").unwrap();

    let apps = vec![
        StartEntry::mock("Visual Studio Code", "code.exe"),
        StartEntry::mock("CodeBlocks", "cb.exe"),
    ];
    let mut usage = HashMap::new();
    usage.insert("code.exe".to_string(), 15);
    let cancel = AtomicBool::new(false);

    let res_app = rank_apps_and_files("code", &apps, &usage, &[tmp.clone()], &cancel);
    assert_eq!(res_app.apps[0].exe, "code.exe");
    let res_file = rank_apps_and_files("budget", &[], &usage, &[tmp.clone()], &cancel);
    assert_eq!(res_file.files.len(), 1);
    assert!(res_file.files[0].ends_with("budget_2026.xlsx"));

    let grid = build_month_grid(2026, 12);
    assert!(grid[0].iter().any(|d| d.day == 1 && d.in_month));
    assert!(grid.iter().flatten().any(|d| d.day == 31 && d.in_month));
    let _ = std::fs::remove_dir_all(&tmp);
}
```

- [ ] **Step 2: Run `cargo test` to verify failure**

Run: `cargo test --manifest-path rust/Cargo.toml`
Expected: FAIL.

- [ ] **Step 3: Implement `popups/start.rs`, `popups/quick.rs`, `popups/calendar.rs`, and wire triggers in `TopBar` and `Dock`**

Dismiss active sheet cleanly on `Esc` or `WM_ACTIVATE(WA_INACTIVE)` and call `drop_pixels()` immediately upon dismissal so popup buffers occupy `0` bytes at rest.

- [ ] **Step 4: Run `cargo test` to verify pass**

Run: `cargo test --manifest-path rust/Cargo.toml`
Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add rust/src/
git commit -m "feat(rust): add focusable StartCard, QuickSheet, and CalendarSheet popups"
```

---

### Task 10: `64 KB` Low-Level Input Thread (`Alt+Tab`, `Win` Shortcuts & Precision Touchpad 3-Finger), `AltTabCard` & CI / `< 25 MB` Verification

**Files:**
- Create: `rust/src/input_thread.rs`, `rust/src/alttab.rs`
- Modify: `rust/src/lib.rs`, `rust/src/main.rs`, `.github/workflows/build.yml`

**Interfaces:**
- Consumes: `SettingsStore`, `D2dEngine`, `DibSurface` (`PresentMode::DwmFrame`), `AppWatch`, `shell`, `popups`
- Produces:
  - `input_thread::MINE_EXTRA: usize = 0x5459_4731` (tags injected `SendInput` events such as `send_win_key(0x09)` so `StartKey` and `AltTabKey` ignore self-injected keys)
  - `input_thread::AltTabKeyState` (`Alt+Tab`, `Shift+Tab`, arrows, `Home`/`End`, `Enter`, `Esc`, Alt `KEYUP` commit; passes standalone `Alt`, `Alt+<key>`, and `Ctrl+Alt+Tab` untouched)
  - `input_thread::StartKeyState` (`Win`, `Win+S`, `Ctrl+Esc` -> Start; `Win+A` -> Quick Settings; `Win+N` -> Calendar; passes all other `Win+<key>` combos through and resets on missed `Win` up)
  - `input_thread::TouchpadTracker` (`OpenThreshold = 0.045`, `StepSpan = 0.065`, `VerticalThreshold = 0.075`, `ReleaseDebounceMs = 45`, `IdleLiftMs = 95`, `HybridGapMs = 15`, 4-finger `Cancel`)
  - `alttab::build_switch_items(wins: &[WinEntry], per_app: bool) -> Vec<AltTabItem>` + `alttab::AltTabWindow` (up to 6 visible cards with scroll, live `DwmRegisterThumbnail`, stationary cursor guard during open animation, quick-close button, `drop_pixels()` on close)

- [ ] **Step 1: Write failing tests for `AltTabKeyState`, `StartKeyState`, `TouchpadTracker`, `build_switch_items` (`win` vs `app`), and dry-run Working Set `< 25 MB`**

```rust
#[test]
fn alttab_touchpad_and_grouping_state_machines_match_tyg_semantics() {
    let t0 = Instant::now();
    let mut ak = AltTabKeyState::new();
    assert_eq!(ak.on_key(WM_SYSKEYDOWN, VK_LMENU, false, false, true, t0), (false, AltCmd::None));
    assert_eq!(ak.on_key(WM_SYSKEYDOWN, 0x44, false, false, true, t0), (false, AltCmd::None)); // Alt+D untouched
    assert_eq!(ak.on_key(WM_SYSKEYDOWN, VK_TAB, true, false, true, t0), (false, AltCmd::None));  // Ctrl+Alt+Tab untouched
    assert_eq!(ak.on_key(WM_SYSKEYDOWN, VK_TAB, false, false, true, t0), (true, AltCmd::OpenNext));
    assert_eq!(ak.on_key(WM_KEYUP, VK_LMENU, false, false, false, t0), (false, AltCmd::Commit));

    let mut tp = TouchpadTracker::new();
    assert_eq!(tp.feed(3, 0.50, 0.50, t0), TouchpadAction::None);
    assert_eq!(tp.feed(3, 0.56, 0.50, t0 + Duration::from_millis(10)), TouchpadAction::StepRight);
    assert_eq!(tp.feed(0, 0.0, 0.0, t0 + Duration::from_millis(15)), TouchpadAction::None); // hybrid 0-gap
    assert_eq!(tp.feed(3, 0.48, 0.50, t0 + Duration::from_millis(25)), TouchpadAction::StepLeft);
    assert_eq!(tp.poll_timeout(t0 + Duration::from_millis(130)), TouchpadAction::Commit);

    let wins = vec![
        WinEntry::mock(102, "chrome.exe", "Docs", 30, 2),
        WinEntry::mock(103, "notepad.exe", "notes", 20, 3),
        WinEntry::mock(101, "chrome.exe", "GitHub", 10, 1),
    ];
    assert_eq!(build_switch_items(&wins, false).len(), 3);
    let grouped = build_switch_items(&wins, true);
    assert_eq!(grouped.len(), 2);
    assert_eq!(grouped[0].win_count, 2);
}
```

- [ ] **Step 2: Run `cargo test` to verify failure**

Run: `cargo test --manifest-path rust/Cargo.toml`
Expected: FAIL.

- [ ] **Step 3: Implement `input_thread.rs`, `alttab.rs`, wire into `main.rs` (including `--smoke-dry` headless self-check verifying Working Set `< 25 MB`), and add Rust build + test steps to `.github/workflows/build.yml`**

Run `WH_KEYBOARD_LL` and `RIDEV_INPUTSINK` (`UsagePage 0x0D / Usage 0x05` via `hid.dll` matching `ReportID` + `IsAbsolute` `HIDP_VALUE_CAPS`) on a dedicated `64 KB`-stack message-pump thread so modal context menus on the UI thread never stall OS input. Add `--smoke-dry` CLI flag (with `TYG_DOCK_DRY=1` + isolated `TYG_DIR`) that initializes `D2dEngine`, `IslandStub`, `TopBar`, `Dock`, and `AltTab`, runs one render & trim cycle offscreen, asserts `working_set_mb() < 25.0`, and exits `0`.

- [ ] **Step 4: Verify full Rust test suite, `--smoke-dry` RAM check, and untouched C# test suite**

Run:
```powershell
cargo test --manifest-path rust/Cargo.toml
cmd /c ".\build-rust.cmd"
$env:TYG_DOCK_DRY = "1"; .\rust\target\release\tyg-rs.exe --smoke-dry; Remove-Item Env:\TYG_DOCK_DRY
$out = Join-Path $env:TEMP "Tyg_csharp_check.exe"; cmd /c ".\build.cmd `"$out`""; cmd /c ".\tests\run.cmd `"$out`""; Remove-Item $out -Force -ErrorAction SilentlyContinue
```
Expected: All Rust unit tests PASS, `--smoke-dry` reports Working Set `< 25.0 MB` and exits `0`, and all 93 C# assertions + static checks PASS with `0` failures.

- [ ] **Step 5: Commit**

```powershell
git add .github/workflows/build.yml rust/
git commit -m "feat(rust): add 64KB low-level input thread, macOS Alt+Tab, 3-finger touchpad, and CI RAM gate"
```
