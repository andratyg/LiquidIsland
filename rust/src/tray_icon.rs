use windows::core::PCWSTR;
use windows::Win32::Foundation::{HWND, POINT};
use windows::Win32::System::LibraryLoader::GetModuleHandleW;
use windows::Win32::UI::Shell::{
    Shell_NotifyIconW, NIF_ICON, NIF_MESSAGE, NIF_TIP, NIM_ADD, NIM_DELETE, NIM_SETVERSION, NOTIFYICONDATAW,
    NOTIFYICON_VERSION_4,
};
use windows::Win32::UI::WindowsAndMessaging::{
    AppendMenuW, CreatePopupMenu, DestroyMenu, GetCursorPos, LoadIconW, PostMessageW, SetForegroundWindow,
    TrackPopupMenu, HICON, IDI_APPLICATION, MENU_ITEM_FLAGS, MF_CHECKED, MF_GRAYED, MF_SEPARATOR, MF_STRING,
    TPM_RETURNCMD, TPM_RIGHTBUTTON, WM_NULL,
};

use crate::config::SettingsStore;
use crate::lang::Lang;

pub const TRAY_ID: u32 = 1;

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum MenuCommand {
    ToggleDeskBar = 100,
    ToggleBarHide,
    ToggleBarWinBtns,
    ToggleBarMenus,
    OpenSettingsIni,
    OpenDataFolder,
    SwitchToCSharp,
    RestoreTaskbar,
    Exit,
}

impl MenuCommand {
    const ALL: [MenuCommand; 9] = [
        Self::ToggleDeskBar,
        Self::ToggleBarHide,
        Self::ToggleBarWinBtns,
        Self::ToggleBarMenus,
        Self::OpenSettingsIni,
        Self::OpenDataFolder,
        Self::SwitchToCSharp,
        Self::RestoreTaskbar,
        Self::Exit,
    ];

    pub fn from_id(id: u32) -> Option<Self> {
        Self::ALL.into_iter().find(|c| *c as u32 == id)
    }
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub enum MenuEntry {
    Title(&'static str),
    Item { cmd: MenuCommand, label: &'static str, checked: bool, enabled: bool },
    Separator,
}

// Same menu on the tray icon and on the pill; labels come from the shared Lang table
pub fn build_menu(s: &SettingsStore) -> Vec<MenuEntry> {
    let bar = s.get("desk", "biasa") == "bar";
    let item = |cmd, id: &str, checked, enabled| MenuEntry::Item { cmd, label: Lang::t(id), checked, enabled };
    vec![
        MenuEntry::Title("Tyg"),
        item(MenuCommand::ToggleDeskBar, "Bar atas", bar, true),
        item(MenuCommand::ToggleBarHide, "Sembunyikan bar atas otomatis", s.get_bool("bar.hide", false), bar),
        item(MenuCommand::ToggleBarWinBtns, "Tombol jendela macOS", s.get_bool("bar.winbtns", true), bar),
        item(MenuCommand::ToggleBarMenus, "Menu aplikasi di bar atas", s.get_bool("bar.menus", true), bar),
        MenuEntry::Separator,
        item(MenuCommand::OpenSettingsIni, "Pengaturan Tyg", false, true),
        item(MenuCommand::OpenDataFolder, "Buka folder data", false, true),
        item(MenuCommand::SwitchToCSharp, "Kembali ke Tyg (C#)", false, true),
        item(MenuCommand::RestoreTaskbar, "Pulihkan taskbar (Tyg)", false, true),
        MenuEntry::Separator,
        item(MenuCommand::Exit, "Keluar", false, true),
    ]
}

// Settings change a menu command makes; the rest are actions the app performs
pub fn apply_toggle(cmd: MenuCommand, s: &mut SettingsStore) -> bool {
    match cmd {
        MenuCommand::ToggleDeskBar => {
            let bar = s.get("desk", "biasa") == "bar";
            s.set_desk_mode(!bar);
        }
        MenuCommand::ToggleBarHide => s.set_bool("bar.hide", !s.get_bool("bar.hide", false)),
        MenuCommand::ToggleBarWinBtns => s.set_bool("bar.winbtns", !s.get_bool("bar.winbtns", true)),
        MenuCommand::ToggleBarMenus => s.set_bool("bar.menus", !s.get_bool("bar.menus", true)),
        _ => return false,
    }
    let _ = s.save();
    true
}

fn wide(s: &str) -> Vec<u16> {
    s.encode_utf16().chain(Some(0)).collect()
}

// Shows the menu at the cursor; None when dismissed
pub fn show_menu(hwnd: HWND, entries: &[MenuEntry]) -> Option<MenuCommand> {
    unsafe {
        let menu = CreatePopupMenu().ok()?;
        let mut texts = Vec::new();
        for e in entries {
            match e {
                MenuEntry::Title(t) => {
                    texts.push(wide(t));
                    let _ = AppendMenuW(menu, MF_STRING | MF_GRAYED, 0, PCWSTR(texts.last().unwrap().as_ptr()));
                }
                MenuEntry::Item { cmd, label, checked, enabled } => {
                    texts.push(wide(label));
                    let mut f: MENU_ITEM_FLAGS = MF_STRING;
                    if *checked {
                        f |= MF_CHECKED;
                    }
                    if !*enabled {
                        f |= MF_GRAYED;
                    }
                    let _ = AppendMenuW(menu, f, *cmd as usize, PCWSTR(texts.last().unwrap().as_ptr()));
                }
                MenuEntry::Separator => {
                    let _ = AppendMenuW(menu, MF_SEPARATOR, 0, PCWSTR::null());
                }
            }
        }
        let mut pt = POINT::default();
        let _ = GetCursorPos(&mut pt);
        // Menus.cs: without foreground the menu never closes on an outside click
        let _ = SetForegroundWindow(hwnd);
        let id = TrackPopupMenu(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON, pt.x, pt.y, None, hwnd, None).0 as u32;
        let _ = PostMessageW(Some(hwnd), WM_NULL, Default::default(), Default::default());
        let _ = DestroyMenu(menu);
        MenuCommand::from_id(id)
    }
}

pub struct AppTrayIcon {
    hwnd: HWND,
    callback: u32,
    added: bool,
}

fn app_icon() -> HICON {
    unsafe {
        let module = GetModuleHandleW(None).unwrap_or_default();
        // Resource 1 from tyg.rc, the same icon as Tyg.exe
        LoadIconW(Some(module.into()), PCWSTR(1 as _))
            .or_else(|_| LoadIconW(None, IDI_APPLICATION))
            .unwrap_or_default()
    }
}

impl AppTrayIcon {
    pub fn new(hwnd: HWND, callback: u32) -> Self {
        let mut t = Self { hwnd, callback, added: false };
        t.add();
        t
    }

    fn data(&self) -> NOTIFYICONDATAW {
        let mut nid = NOTIFYICONDATAW {
            cbSize: std::mem::size_of::<NOTIFYICONDATAW>() as u32,
            hWnd: self.hwnd,
            uID: TRAY_ID,
            uFlags: NIF_MESSAGE | NIF_ICON | NIF_TIP,
            uCallbackMessage: self.callback,
            hIcon: app_icon(),
            ..Default::default()
        };
        for (d, c) in nid.szTip.iter_mut().zip("Tyg".encode_utf16()) {
            *d = c;
        }
        nid
    }

    // Also after Explorer restarts (TaskbarCreated)
    pub fn add(&mut self) {
        let mut nid = self.data();
        unsafe {
            let _ = Shell_NotifyIconW(NIM_DELETE, &nid);
            self.added = Shell_NotifyIconW(NIM_ADD, &nid).as_bool();
            nid.Anonymous.uVersion = NOTIFYICON_VERSION_4;
            let _ = Shell_NotifyIconW(NIM_SETVERSION, &nid);
        }
    }

    pub fn is_added(&self) -> bool {
        self.added
    }
}

impl Drop for AppTrayIcon {
    fn drop(&mut self) {
        let nid = self.data();
        unsafe {
            let _ = Shell_NotifyIconW(NIM_DELETE, &nid);
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn store(tag: &str) -> SettingsStore {
        let d = std::env::temp_dir().join(format!("tyg_rs_t4_menu_{tag}_{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&d);
        std::fs::create_dir_all(&d).unwrap();
        SettingsStore::load_from(&d)
    }

    #[test]
    fn menu_reflects_desk_mode_and_bar_options() {
        let mut s = store("a");
        let m = build_menu(&s);
        let find = |m: &[MenuEntry], c: MenuCommand| {
            m.iter()
                .find_map(|e| match e {
                    MenuEntry::Item { cmd, checked, enabled, .. } if *cmd == c => Some((*checked, *enabled)),
                    _ => None,
                })
                .unwrap()
        };
        assert_eq!(find(&m, MenuCommand::ToggleDeskBar), (false, true));
        assert_eq!(find(&m, MenuCommand::ToggleBarHide), (false, false), "bar options grey out in Biasa");

        assert!(apply_toggle(MenuCommand::ToggleDeskBar, &mut s));
        assert_eq!(s.get("desk", ""), "bar");
        let m = build_menu(&s);
        assert_eq!(find(&m, MenuCommand::ToggleDeskBar), (true, true));
        assert_eq!(find(&m, MenuCommand::ToggleBarWinBtns), (true, true));

        assert!(apply_toggle(MenuCommand::ToggleBarMenus, &mut s));
        assert!(!s.get_bool("bar.menus", true));
        assert!(!apply_toggle(MenuCommand::Exit, &mut s), "actions are not settings");
        assert!(apply_toggle(MenuCommand::ToggleDeskBar, &mut s));
        assert_eq!(s.get("desk", ""), "biasa");
    }

    #[test]
    fn command_ids_roundtrip() {
        for c in MenuCommand::ALL {
            assert_eq!(MenuCommand::from_id(c as u32), Some(c));
        }
        assert_eq!(MenuCommand::from_id(0), None, "dismissed menu");
    }
}
