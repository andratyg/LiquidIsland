# Tyg Rust Migration: Overall Roadmap & Stage 1 Desktop Shell Design

Date: 2026-12-03
Status: Draft (awaiting user approval)

## 1. Intent and Why

Tyg (`d:\LiquidIsland`) is currently a single-executable Windows desktop shell and Dynamic Island utility written in C# on `.NET Framework 4.8` (`165` `.cs` files, `63,833` lines in `src/`). In live operation with TopBar, Dock, Alt+Tab, and Precision Touchpad active, the C# process holds roughly `47 MB` Working Set and `75 MB` Private Bytes due to `.NET CLR` runtime metadata, JIT codegen, GC heaps, and GDI+ `System.Drawing.Bitmap` surfaces.

The goal of this initiative is to migrate Tyg incrementally in this repository to **native Rust** so steady-state RAM usage drops substantially while preserving **100% of Tyg's existing features, settings, encrypted secrets, and single-`.exe` portability** by completion, without breaking the working C# `Tyg.exe` during transition.

## 2. Sizing & Four-Stage Migration Roadmap

Migrating `63,833` lines of Windows shell, audio, AI, and utility code is a multi-project effort. Rather than attempting an all-at-once rewrite, the migration is split into four sequential stages inside a side-by-side `rust/` Cargo workspace. Each stage produces a runnable, testable `tyg-rs.exe` sharing `%APPDATA%\Tyg`, and stages 2 through 4 will each get their own focused spec and plan before implementation:

1. **Stage 1: Core Foundation + Desktop Shell (covered in full by this spec)**
   - Shared `settings.ini` reader/writer, `Lang` localization (`id`/`en`), DPAPI helper, crash-safe taskbar guardian (`--restore` and panic hook), idle working-set memory trimmer, Direct2D + DirectWrite window renderer, system tray icon/menu, standalone compact **Island pill** (eyes + clock in both `Biasa` and `Bar atas` modes), **Bar Atas (`TopBar`)**, **Dock** (taskbar replacement, pinned/running apps, live DWM hover previews, telemetry + battery widgets, Start/Quick Settings/Calendar/Downloads/Trash popups), **macOS Liquid Glass `Alt+Tab`**, and **Precision Touchpad 3-finger gestures**.
2. **Stage 2: Dynamic Island & Core Panels**
   - Full Dynamic Island notch/pill/corner/side modes, spring morph animations, compact eye expressions, volume/brightness/device HUDs, edge light progress, Overview, Music & synced lyrics (`LRCLIB`/`NetEase` + WASAPI visualizer + floating LyricWindow), Control tile grid, Windows Notification Listener (`Messages` & dedup), Shelf & RAM clipboard, and Kuliah/iCal schedule & tasks.
3. **Stage 3: Full Settings Window, Coding Agents & Phone Companion**
   - Native Direct2D Settings window (`Prefs` categories, search, import/export, `WhatsNew`, onboarding tour), `127.0.0.1` coding agent hook server & CLI (`--relay`, `--notify`, `--run`, `--statusline`, diff permission cards, Claude/Codex/Antigravity/Copilot quotas), theme packs (`themes\<name>`), and local encrypted Android Phone companion (`AES-256` + `HMAC-SHA256`, QR pairing, OTP, file share).
4. **Stage 4: Voice, AI Assistant, Utilities & Cutover**
   - Hold-to-dictate (`whisper.cpp` offline & cloud STT, dictionary/snippets, `DesktopPark`), continuous offline wake-word recognition (COM SAPI 5.4 / WinRT Speech), dual-stream meeting transcription, `Suruh Tyg` chat & text rewrite, screenshot editor + Windows OCR + color picker, teleprompter & camera mirror, file converter & `PdfLite`, Downloads tidy, GitHub SHA-256 auto-updater, and final cutover replacing C# `Tyg.exe` in `build.yml` / `release.yml`.

## 3. Approaches Considered

Three starting strategies were evaluated with the user:

- **Option 1 (Selected): Standalone `rust/` Workspace Starting with Foundation + Desktop Shell (`TopBar` + `Dock` + `Alt+Tab` + `Touchpad`)**
  - *Pros*: Immediately eliminates `.NET CLR` and WinForms overhead on the always-on desktop surfaces the user runs all day; proves real RAM savings in Stage 1; leaves `src/*.cs` untouched so C# `Tyg.exe` remains a fallback at any moment; shares `%APPDATA%\Tyg\settings.ini` seamlessly.
  - *Tradeoffs*: Dynamic Island panels, full Settings window, voice/AI, and file utilities remain in C# until Stages 2-4 (or require switching back to `Tyg.exe` when needed).
- **Option 2: Standalone `rust/` Workspace Starting with Dynamic Island + Music First**
  - *Pros*: Brings the signature notch/pill animations to Rust first.
  - *Tradeoffs*: Cannot replace the Windows taskbar or provide `TopBar`, `Dock`, `Alt+Tab`, and 3-finger touchpad gestures until Stage 2, making daily desktop shell testing less practical for the user's current workflow.
- **Option 3: Hybrid C# Host + Rust Native `.dll` Backend First, UI Last**
  - *Pros*: Keeps 100% of features active in one process from day one.
  - *Tradeoffs*: Retains the ~45+ MB `.NET CLR` + WinForms memory baseline until the very last stage (working directly against the primary low-RAM goal) and introduces multi-file `.dll` packaging friction against Tyg's single-`.exe` model.

The user selected **Option 1**.

## 4. Stage 1 Goals, Non-Goals, and Anti-Goals

### Goals
1. **Measurable Low-RAM Native Binary**: Build a standalone x64 Windows executable (`rust/target/release/tyg-rs.exe`) with zero external runtime dependencies beyond standard Windows 10/11 OS libraries, targeting **under `25 MB` steady-state Working Set** when idle with `TopBar`, `Dock`, `Alt+Tab`, and `Touchpad` enabled.
2. **100% Config & Secret Compatibility**: Read and atomically write `%APPDATA%\Tyg\settings.ini` using the exact key names, `1`/`0` boolean encoding, `desk.prev` base64 snapshot format, `TYG_DIR` test isolation, and `CryptProtectData`/`CryptUnprotectData` (DPAPI) binary format used by `src/Base.cs`. Watch `settings.ini` via `ReadDirectoryChangesW` so external edits apply live.
3. **Crash-Safe Taskbar Lifecycle & Coexistence**:
   - Implement `Taskbar` hide/watch/restore (`SHAppBarMessage` `ABS_AUTOHIDE` + `ShowWindow(SW_HIDE)` on `Shell_TrayWnd` and `Shell_SecondaryTrayWnd` + `SetWinEventHook` `EVENT_OBJECT_SHOW`), matching `src/Taskbar.cs`.
   - Support `tyg-rs.exe --restore` to restore all Windows taskbars immediately.
   - Install a Rust panic hook and `WM_ENDSESSION` / `WM_CLOSE` teardown guard so `Shell_TrayWnd` is always restored on exit or panic.
   - Coordinate cleanly with C# `Tyg.exe` via the shared `Local\TygIsland` mutex, supporting `--after <pid>` and `--takeover` (signals an existing Tyg window to close gracefully and waits up to 10s before acquiring the mutex) so switching between `Tyg.exe` and `tyg-rs.exe` never double-hooks the keyboard or strands the taskbar.
   - Provide a *"Kembali ke Tyg (C#)"* action in the Tray and TopBar eye menus that spawns sibling `Tyg.exe --after <current_pid>` and exits cleanly, since C# `Tyg.exe` only accepts `--after <pid>` (not `--takeover`).
   - Do **not** overwrite `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\Tyg` (`AutoStart.SyncPath`) from `tyg-rs.exe` during Stages 1-3 so the user's Windows login startup continues launching stable `Tyg.exe` until Stage 4 cutover.
4. **Compact Island Pill (`IslandStub`) & Bar Atas (`TopBar`) Parity**:
   - **Compact Island Pill (`Biasa` & `Bar atas`)**: Standalone always-on compact notch/pill `HWND` honoring `place` (`top`, `top-left`, `top-right`, `left`, `right`), fullscreen auto-hide, eye blink/cursor-follow + optional side clock, and right-click context menu. Ensures `Biasa` mode (`desk=biasa`, `dockbar.on=0`) always presents a visible, responsive UI and carries directly into Stage 2.
   - **Bar Atas (`desk=bar`)**: Full-width layered glass bar along the primary/configured monitor top edge (leaving the center notch gap for the compact Island pill), reserving work area via `SHAppBarMessage` when `bar.hide=0` and sliding on top-edge hover when `bar.hide=1`.
   - Left cluster: Tyg eye menu (toggle `Biasa` / `Bar atas`, `bar.hide`, `bar.winbtns`, `bar.menus`, *"Pengaturan Tyg"* opening `settings.ini` with live reload, *"Kembali ke Tyg (C#)"*, Windows Settings, Lock/Sleep/Restart/Shutdown, Exit), 1-click macOS window control dots (`Tutup`, `Minimalkan`, `Maksimalkan/Pulihkan`) for the active foreground window, active app title menu (`Sembunyikan`, `Keluar`), and optional `Berkas`, `Edit`, `Tampilan`, `Jendela`, `Bantuan` shortcut menus (`Ctrl+Shift+C/V` aware for terminals, window snap/maximize/always-on-top).
   - Right cluster: system tray icons (`Shell_TrayWnd` notification area relay when replacing taskbar), telemetry readouts (`bar.disk`, `bar.net`, `bar.system` CPU & RAM GB, `bar.gpu` PDH 3D engine, `bar.fps` RTSS shared memory or display refresh rate) with right-to-left overflow guard, volume status (mouse wheel adjusts system volume), network/Wi-Fi & battery indicators (open Quick Settings card), search icon (opens Tyg Start card), and date/clock (opens Calendar card).
5. **Dock Parity (`dockbar.on=1`)**:
   - Bottom layered glass bar (`float` capsule or `full` width), wave icon magnification (`dockbar.magnify`, `dockbar.mag`), hide modes (`never`, `auto`, `smart`), screen space reservation (`dockbar.reserve`), and taskbar pin import (`dockbar.pins`) + live running window enumeration/grouping (`RegisterShellHookWindow` + WinEvent foreground tracking).
   - App icon interactions: left-click activate or minimize (`dockbar.clickmin`), Shift+click / middle-click new instance, Ctrl+Shift+click run as admin, mouse-wheel per-app WASAPI audio session volume, drag-to-reorder pins, file drop to open with app, hover live DWM window preview card (`dockbar.previews`), Downloads stack popup (`dockbar.downloads`, 10 newest files), and Recycle Bin item (`dockbar.trash`, click to open, right-click to empty via `SHEmptyRecycleBinW`).
   - Essential shell popup cards anchored to Dock or TopBar:
     - **Tyg Start**: pinned (`start.pins`), recent (`start-usage.txt` frecency), and all Start apps, Settings links, and fast local user-folder file search (COM OLEDB `SystemIndex` query deferred to Stage 3).
     - **Quick Settings**: volume slider & output audio device selector, screen brightness slider, and 6 control tiles (Wi-Fi radio toggle + shortcut to `ms-settings:network-wifi`, Bluetooth radio toggle + shortcut to `ms-settings:bluetooth`, Mic mute via WASAPI capture endpoint, Senyap/DND flag, Windows Dark mode, and Awake `SetThreadExecutionState` with timed durations; in-card `wlanapi` WPA2/WPA3 XML password join UI and `SetupAPI` BT battery % deferred to Stage 3).
     - **Calendar**: month grid with today highlight and month navigation.
   - Dock widgets in Stage 1 (`Biasa` mode or `dockbar.topwidgets=1`): renders `clock`, `battery`, `system`, `gpu`, `fps`, `disk`, and `net`. Deferred Stage 2 items (`dockbar.shelf` Rak, `media`, `ai`, `timer`, `weather`, `pray`, `notes`) are cleanly omitted in Stage 1 rather than rendered as non-functional buttons, while preserving their keys untouched in `settings.ini`.
6. **macOS Liquid Glass `Alt+Tab` (`dockbar.alttab=1`) & Precision Touchpad (`dockbar.touchpad`)**:
   - `WH_KEYBOARD_LL` switcher (`Alt+Tab`, `Alt+Shift+Tab`, arrows, `Home`/`End`, `Enter`, `Esc`, Alt release commit, mouse hover move guard, close button) leaving standalone `Alt`, `Alt+<key>`, and `Ctrl+Alt+Tab` untouched; supports both `Per jendela` (`win`) and `Per aplikasi` (`app`) via `dockbar.alttab.group`, rendering live `DwmRegisterThumbnail` previews inside up to 6 visible glass cards.
   - `TouchpadHost` + `TouchpadTracker` (`UsagePage 0x0D / Usage 0x05`, `RIDEV_INPUTSINK`, `hid.dll`) supporting `auto` / `always` / `off`, 3-finger left/right scrubbing `Alt+Tab`, 3-finger up (`Win+Tab` tagged with `StartKey::MINE`), 3-finger down (`ToggleDesktop`), hybrid `ContactCount == 0` packet tolerance, and 4-finger cancel.
   - `Win` key & shell shortcuts (`Win`, `Win+S`, `Ctrl+Esc` -> Tyg Start; `Win+A` -> Quick Settings; `Win+N` -> Calendar) when `dockbar.replace=1` and `dockbar.winkey=1`.

### Non-Goals (Deferred to Stages 2-4)
- Full Dynamic Island expanded panel tabs (Music lyrics, Coding Agents, Kuliah, Messages list, Converter, Shelf UI).
- Full graphical Settings window (`Prefs`); Stage 1 exposes core shell toggles directly in the tray/Tyg eye context menus and reloads `settings.ini` live on edit.
- Dictation, Whisper STT, continuous voice commands, `Suruh Tyg` LLM chat, Phone sync, Screenshot OCR editor, Teleprompter, and Auto-Update.

### Anti-Goals
- Do **not** modify, break, or delete any existing C# file in `src/` or `tests/` during Stage 1. `.\build.cmd` and `.\tests\run.cmd` for C# must continue passing 100%.
- Do **not** introduce WebView2, Electron, Tauri, wgpu/Vulkan swapchains per popup, or heavyweight GUI frameworks that inflate Working Set RAM.
- Do **not** use `tokio` or heavy async runtimes in Stage 1; keep thread count and binary footprint minimal.

## 5. Technical Architecture (Builder's Calls)

The following technical choices are settled by the builder to maximize RAM efficiency, visual fidelity, and build simplicity on Windows:

1. **Rendering Engine (`Direct2D` + `DirectWrite` Dual Presentation Modes)**:
   - Non-focusable per-pixel alpha bars (`IslandStub`, `TopBar`, `Dock`) use `WS_POPUP | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST` presented via `UpdateLayeredWindow` from a 32-bit premultiplied ARGB `DIBSection` bound to a shared `ID2D1DCRenderTarget`.
   - Surfaces hosting live DWM thumbnails (`AltTabCard`, `DockCard` hover preview) omit `WS_EX_LAYERED` and use `DwmExtendFrameIntoClientArea(-1)` + `BitBlt` from the `DIBSection` so `DwmRegisterThumbnail` composites live window previews cleanly.
   - Interactive popup sheets (`StartCard`, `QuickSheet`, `CalendarSheet`) omit `WS_EX_NOACTIVATE` so keyboard input (Start search query, `Esc` to close) and `WM_ACTIVATE` focus-loss dismissal work naturally.
   - Hidden surfaces (`AltTabCard` when closed, popup cards when dismissed, `TopBar` when in `Biasa` mode) **drop their pixel buffers (`DIBSection`) immediately upon close** rather than keeping large offscreen bitmaps allocated at rest.
   - Glass backdrop tinting samples and downscales desktop wallpaper (`SystemParametersInfoW(SPI_GETDESKWALLPAPER)`) once at `1/8` resolution (~`240x135` px, `< 130 KB` RAM) blurred on load and invalidated only on `WM_SETTINGCHANGE`, matching Tyg's Liquid Glass look with near-zero memory cost.
2. **Minimal Crate Graph**:
   - `windows-sys` / `windows` (v0.58+, selecting only required Win32, Direct2D, DirectWrite, Dwm, Hid, CoreAudio, Shell, Security/Cryptography, Devices/Radios features).
   - Zero heavy third-party parsers needed in Stage 1: `settings.ini` (`key=value`), base64, and INI theme colors are parsed in tiny zero-bloat Rust modules.
   - Release profile tuned for lean memory and size (`opt-level = "s"`, `lto = "thin"`, `codegen-units = 1`, `panic = "unwind"` so the panic hook always runs taskbar restore cleanly before exit, `strip = "symbols"`).
3. **Threading & Memory Discipline**:
   - Main thread: Win32 STA UI message pump (`GetMessageW` / `DispatchMessageW`) + `SetTimer` animation pacer (active `~60-120 Hz` **only** while springs are moving; `0` animation wakeups when stationary).
   - Dedicated small-stack (`64 KB` stack reserve) Win32 message-pump threads where OS responsiveness requires isolation from UI modal menus or shell icon lookups:
     1. Low-level input thread (`WH_KEYBOARD_LL` for `Alt+Tab` & `Win` shortcuts + `RIDEV_INPUTSINK` Precision Touchpad Raw Input) so `TrackPopupMenu` or `SHGetFileInfoW` on the UI thread never triggers Windows `LowLevelHooksTimeout`.
     2. `TrayHost` (`Shell_TrayWnd` notification icon `WM_COPYDATA` relay, active when replacing taskbar).
     3. Telemetry sampler thread (ticks every `2s` only when at least one telemetry widget/bar item is enabled; sleeps on `Condvar` otherwise).
   - Idle memory trimmer (`src/memory.rs`): 3 seconds after animations/popups settle, calls `SetProcessWorkingSetSize(GetCurrentProcess(), usize::MAX, usize::MAX)` and drops transient icon/search caches if Private Bytes exceed `60 MB`.
4. **Repository & Build Layout**:
   - `rust/Cargo.toml` and `rust/src/...` alongside `rust/build.rs` (embeds `../src/Tyg.ico` and DPI/compatibility manifest via `rc.exe` / Win32 resource compilation).
   - `build-rust.cmd` helper at repo root (`cargo build --manifest-path rust/Cargo.toml --release` + copies or outputs `rust\target\release\tyg-rs.exe`).
   - `.gitignore` adds `/rust/target/`.
   - Automated unit & headless integration tests via `cargo test --manifest-path rust/Cargo.toml` covering `settings.ini` roundtrip, `desk.prev` restore, `Lang` lookup, `TouchpadTracker` state machine, `AltTabKey` state machine & MRU grouping (`win` vs `app`), telemetry formatting, and `TYG_DOCK_DRY=1` layout geometry, plus CI verification in `.github/workflows/build.yml`.
