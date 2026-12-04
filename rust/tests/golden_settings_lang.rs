// Parity with the C# Tyg.exe: answers recorded by tests/golden/export.ps1
use std::path::PathBuf;

use serde_json::Value;
use tyg_rs::config::{parse_line, SettingsStore};
use tyg_rs::lang::Lang;

fn golden(name: &str) -> Value {
    let path = PathBuf::from(env!("CARGO_MANIFEST_DIR")).join("tests").join("golden").join(name);
    let text = std::fs::read_to_string(&path).unwrap_or_else(|e| panic!("{}: {e}", path.display()));
    serde_json::from_str(&text).unwrap()
}

fn temp_dir(tag: &str) -> PathBuf {
    let d = std::env::temp_dir().join(format!("tyg_rs_golden_{tag}_{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&d);
    std::fs::create_dir_all(&d).unwrap();
    d
}

#[test]
fn settings_parse_line_matches_csharp() {
    let g = golden("settings.json");
    let mut bad = Vec::new();
    for case in g["parse"].as_array().unwrap() {
        let raw = case["raw"].as_str().unwrap();
        let want = case["ok"].as_bool().unwrap().then(|| (case["key"].as_str().unwrap(), case["value"].as_str().unwrap()));
        let got = parse_line(raw);
        if got != want {
            bad.push(format!("{raw:?}: rust {got:?}, c# {want:?}"));
        }
    }
    assert!(bad.is_empty(), "parse differences:\n{}", bad.join("\n"));
}

#[test]
fn settings_typed_reads_match_csharp() {
    let g = golden("settings.json");
    let dir = temp_dir("typed");
    let mut s = SettingsStore::load_from(&dir);
    let mut bad = Vec::new();
    for case in g["typed"].as_array().unwrap() {
        let v = case["value"].as_str().unwrap();
        s.set_str("probe", v);
        let got = (s.get_bool("probe", true), s.get_bool("probe", false), s.get_int("probe", -99) as i64, s.has("probe"));
        let want = (
            case["bool_fallback_true"].as_bool().unwrap(),
            case["bool_fallback_false"].as_bool().unwrap(),
            case["int_fallback_m99"].as_i64().unwrap(),
            case["has"].as_bool().unwrap(),
        );
        if got != want {
            bad.push(format!("{v:?}: rust {got:?}, c# {want:?}"));
        }
    }
    let _ = std::fs::remove_dir_all(&dir);
    assert!(bad.is_empty(), "typed read differences:\n{}", bad.join("\n"));
}

#[test]
fn settings_file_bytes_match_csharp_save() {
    let g = golden("settings.json");
    let dir = temp_dir("save");
    let mut s = SettingsStore::load_from(&dir);
    for pair in g["save"]["set"].as_array().unwrap() {
        s.set_str(pair[0].as_str().unwrap(), pair[1].as_str().unwrap());
    }
    s.save().unwrap();
    let got = std::fs::read_to_string(dir.join("settings.ini")).unwrap();
    let _ = std::fs::remove_dir_all(&dir);
    assert_eq!(got, g["save"]["text"].as_str().unwrap(), "settings.ini must come out byte-identical to C#");
}

#[test]
fn every_rust_lang_entry_matches_csharp_lang_table() {
    let g = golden("lang.json");
    let cs: std::collections::HashMap<&str, &str> = g["entries"]
        .as_array()
        .unwrap()
        .iter()
        .map(|e| (e[0].as_str().unwrap(), e[1].as_str().unwrap()))
        .collect();
    // Only the Rust build needs these: the way back to the C# Tyg during the migration
    const RUST_ONLY: &[&str] = &["Kembali ke Tyg (C#)"];
    let mut bad = Vec::new();
    for &(id, en) in Lang::entries() {
        if RUST_ONLY.contains(&id) {
            continue;
        }
        match cs.get(id) {
            None => bad.push(format!("missing in C#: {id:?}")),
            Some(&want) if want != en => bad.push(format!("{id:?}: rust {en:?}, c# {want:?}")),
            _ => {}
        }
    }
    assert!(bad.is_empty(), "Lang differences:\n{}", bad.join("\n"));
}
