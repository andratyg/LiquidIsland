#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

use std::ffi::OsStr;
use std::os::windows::ffi::OsStrExt;
use std::process::ExitCode;

use windows::core::PCWSTR;
use windows::Win32::UI::WindowsAndMessaging::{MessageBoxW, MB_ICONINFORMATION, MB_OK};

use tyg_rs::config::SettingsStore;
use tyg_rs::lang::Lang;
use tyg_rs::lifecycle::{self, CliArgs};
use tyg_rs::companion;
use tyg_rs::stub_window;
use tyg_rs::taskbar::{self, TaskbarController};

fn wide(s: &str) -> Vec<u16> {
    OsStr::new(s).encode_wide().chain(Some(0)).collect()
}

fn load_settings() -> SettingsStore {
    let settings = SettingsStore::load();
    // Program.cs: exact "en", so "EN" stays Indonesian there too
    Lang::set_english(settings.get("lang", "id") == "en");
    settings
}

// Program.cs RestoreDesk: taskbar back after Tyg stopped without giving it back
fn restore_desk() -> ExitCode {
    let mut settings = load_settings();
    TaskbarController::new().restore_all(&mut settings);
    TaskbarController::show_all();
    let text = wide(Lang::t("Taskbar Windows sudah dikembalikan."));
    let caption = wide("Tyg");
    unsafe {
        MessageBoxW(None, PCWSTR(text.as_ptr()), PCWSTR(caption.as_ptr()), MB_OK | MB_ICONINFORMATION);
    }
    ExitCode::SUCCESS
}

// Hybrid: launched by the C# Tyg; no island, no tray, no taskbar work
fn run_companion(parent_pid: Option<u32>, test_dir: Option<&std::path::Path>) -> ExitCode {
    let name = lifecycle::mutex_name_for(lifecycle::COMPANION_MUTEX_BASE, test_dir);
    let Some(_owner) = lifecycle::acquire_named(&name) else {
        return ExitCode::SUCCESS;
    };
    match companion::run(parent_pid) {
        Ok(()) => ExitCode::SUCCESS,
        Err(_) => ExitCode::FAILURE,
    }
}

fn main() -> ExitCode {
    let args: CliArgs = lifecycle::parse_args(std::env::args().skip(1));
    if args.restore {
        return restore_desk();
    }
    let test_dir = lifecycle::test_dir_from_env();
    if args.companion {
        return run_companion(args.parent_pid, test_dir.as_deref());
    }
    let Some(_instance) = lifecycle::acquire_instance(args.takeover, args.after_pid, test_dir.as_deref()) else {
        return ExitCode::SUCCESS;
    };
    taskbar::install_panic_hook();
    let settings = load_settings();
    match stub_window::run(settings) {
        Ok(()) => ExitCode::SUCCESS,
        Err(e) => {
            let text = wide(&format!("Tyg: {e}"));
            let caption = wide("Tyg");
            unsafe {
                MessageBoxW(None, PCWSTR(text.as_ptr()), PCWSTR(caption.as_ptr()), MB_OK | MB_ICONINFORMATION);
            }
            ExitCode::FAILURE
        }
    }
}
