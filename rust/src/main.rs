#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

use tyg_rs::config::SettingsStore;
use tyg_rs::lang::Lang;

fn main() {
    let settings = SettingsStore::load();
    let en = settings.get("lang", "id").eq_ignore_ascii_case("en");
    Lang::set_english(en);
}
