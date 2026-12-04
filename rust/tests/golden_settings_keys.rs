// Every settings.ini key the Rust code reads must exist in C# with the same kind and default.
// Registry: tests/golden/settings-keys.ps1 -> tests/golden/settings-keys.json
use std::collections::HashMap;
use std::path::{Path, PathBuf};

use serde_json::Value;

#[derive(Debug)]
struct Read {
    file: String,
    key: String,
    kind: &'static str,
    default: String,
}

fn rs_files(dir: &Path, out: &mut Vec<PathBuf>) {
    for e in std::fs::read_dir(dir).unwrap().flatten() {
        let p = e.path();
        if p.is_dir() {
            rs_files(&p, out);
        } else if p.extension().is_some_and(|x| x == "rs") {
            out.push(p);
        }
    }
}

// `const NAME: &str = "value";` in the same file
fn consts(text: &str) -> HashMap<String, String> {
    let mut m = HashMap::new();
    for line in text.lines() {
        let l = line.trim().trim_start_matches("pub ");
        let Some(rest) = l.strip_prefix("const ") else { continue };
        let Some((name, val)) = rest.split_once(": &str = \"") else { continue };
        if let Some(v) = val.strip_suffix("\";") {
            m.insert(name.trim().to_string(), v.to_string());
        }
    }
    m
}

fn literal_or_const(arg: &str, consts: &HashMap<String, String>) -> Option<String> {
    let a = arg.trim();
    if let Some(s) = a.strip_prefix('"').and_then(|s| s.strip_suffix('"')) {
        return Some(s.to_string());
    }
    consts.get(a).cloned()
}

fn scan(file: &Path) -> Vec<Read> {
    let text = std::fs::read_to_string(file).unwrap();
    // Unit tests write odd keys on purpose
    let body = text.split("#[cfg(test)]").next().unwrap_or("");
    let cs = consts(&text);
    let mut out = Vec::new();
    for (pat, kind) in [(".get_bool(", "bool"), (".get_int(", "int"), (".get(", "str")] {
        let mut rest = body;
        while let Some(i) = rest.find(pat) {
            rest = &rest[i + pat.len()..];
            let Some(end) = rest.find(')') else { break };
            let args = &rest[..end];
            let Some((k, d)) = args.split_once(',') else { continue };
            let Some(key) = literal_or_const(k, &cs) else { continue };
            out.push(Read { file: file.file_name().unwrap().to_string_lossy().into(), key, kind, default: d.trim().to_string() });
        }
    }
    out
}

fn normalize_cs_default(d: &str) -> String {
    d.trim().trim_matches('"').to_string()
}

#[test]
fn rust_settings_reads_match_csharp_kind_and_default() {
    let root = PathBuf::from(env!("CARGO_MANIFEST_DIR"));
    let reg: Value = serde_json::from_str(&std::fs::read_to_string(root.join("tests/golden/settings-keys.json")).unwrap()).unwrap();
    let cs: HashMap<String, &Value> = reg["keys"].as_array().unwrap().iter().map(|e| (e["key"].as_str().unwrap().to_string(), e)).collect();

    let mut files = Vec::new();
    rs_files(&root.join("src"), &mut files);
    let reads: Vec<Read> = files.iter().flat_map(|f| scan(f)).collect();
    assert!(reads.iter().any(|r| r.key == "dockbar.taskbar.hidden"), "scanner must resolve consts: {reads:?}");

    let mut bad = Vec::new();
    for r in &reads {
        // Desk snapshot keys are moved as raw strings, not read with a default
        if r.default.is_empty() {
            continue;
        }
        let Some(e) = cs.get(&r.key) else {
            bad.push(format!("{}: key {:?} is not read anywhere in C#", r.file, r.key));
            continue;
        };
        let kinds: Vec<&str> = e["kinds"].as_array().unwrap().iter().map(|k| k.as_str().unwrap()).collect();
        if !kinds.contains(&r.kind) {
            bad.push(format!("{}: {:?} read as {} in Rust, C# reads it as {kinds:?}", r.file, r.key, r.kind));
        }
        let defaults: Vec<String> = e["defaults"].as_array().unwrap().iter().map(|d| normalize_cs_default(d.as_str().unwrap())).collect();
        let rd = r.default.trim_matches('"').to_string();
        // Rust passes the fallback through from a caller: nothing literal to compare
        let literal = r.default.starts_with('"') || r.default == "true" || r.default == "false" || r.default.parse::<i64>().is_ok();
        if literal && !defaults.contains(&rd) {
            bad.push(format!("{}: {:?} default {:?} in Rust, C# uses {defaults:?}", r.file, r.key, rd));
        }
    }
    assert!(bad.is_empty(), "settings key differences:\n{}", bad.join("\n"));
}
