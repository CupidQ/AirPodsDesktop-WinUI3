use super::{storage::Store, Issue, Settings};
use std::fs;
use std::path::PathBuf;

struct Temp(PathBuf);
impl Temp {
    fn new(name: &str) -> Self {
        let root = std::env::temp_dir().join(format!(
            "apd-{}-{name}-{:?}",
            std::process::id(),
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap()
                .as_nanos()
        ));
        fs::create_dir(&root).unwrap();
        Self(root)
    }
    fn file(&self) -> PathBuf {
        self.0.join("settings.json")
    }
    fn open(&self) -> Store {
        Store::open(Some(self.file()))
    }
}
impl Drop for Temp {
    fn drop(&mut self) {
        let _ = fs::remove_dir_all(&self.0);
    }
}

#[test]
fn upgrade_keeps_the_previous_release_device_and_preferences() {
    let t = Temp::new("v011");
    let original = include_bytes!("../../tests/fixtures/settings-v0.1.1.json");
    fs::write(t.file(), original).unwrap();
    let mut store = t.open();
    assert_eq!(store.issue, None);
    let mut expected = Settings {
        rssi_min: -70,
        bound_device_address: 0x0200_0000_0001,
        bound_device_name: "测试耳机".into(),
        automatic_ear_detection: false,
        low_audio_latency: true,
        auto_start: false,
        theme: "dark".into(),
        language: "zh-CN".into(),
        show_popup_on_connect: false,
    };
    assert_eq!(store.value, expected);
    assert_eq!(fs::read(t.file()).unwrap(), original);
    expected.theme = "light".into();
    store.save(expected.clone()).unwrap();
    assert_eq!(t.open().value, expected);
}

#[test]
fn legacy_utf8_unknowns_and_noop_save() {
    let t = Temp::new("legacy");
    let original = "\u{FEFF}{\"theme\":\"dark\",\"plugin\":{\"label\":\"自定义\"}}";
    fs::write(t.file(), original).unwrap();
    let mut store = t.open();
    let mut value = store.value.clone();
    assert_eq!(value.theme, "dark");
    store.save(value.clone()).unwrap();
    assert_eq!(fs::read_to_string(t.file()).unwrap(), original);
    value.rssi_min = -60;
    store.save(value.clone()).unwrap();
    let json: serde_json::Value = serde_json::from_slice(&fs::read(t.file()).unwrap()).unwrap();
    assert_eq!(json["plugin"]["label"], "自定义");
    assert_eq!(t.open().value, value);
}

#[test]
fn incompatible_files_are_preserved_without_rearming_ear_actions() {
    let t = Temp::new("broken");
    for (bad, issue) in [
        ("{", Issue::Invalid),
        ("[]", Issue::Invalid),
        (r#"{"schema":2}"#, Issue::Newer),
        (
            r#"{"bound_device_address":281474976710656}"#,
            Issue::Invalid,
        ),
        (r#"{"rssi_min":-500}"#, Issue::Invalid),
        (r#"{"theme":"lavender"}"#, Issue::Invalid),
    ] {
        fs::write(t.file(), bad).unwrap();
        let mut s = t.open();
        assert_eq!(s.save(Settings::default()), Err(issue));
        assert!(!s.value.automatic_ear_detection);
        assert_eq!(fs::read_to_string(t.file()).unwrap(), bad);
    }
    fs::write(t.file(), vec![b' '; 1024 * 1024 + 1]).unwrap();
    assert_eq!(t.open().issue, Some(Issue::TooLarge));
}

#[test]
fn stale_or_failed_writes_do_not_replace_the_live_snapshot() {
    let t = Temp::new("concurrent");
    let mut first = t.open();
    let mut other = t.open();
    let expected = Settings {
        rssi_min: -55,
        ..Settings::default()
    };
    first.save(expected.clone()).unwrap();
    assert_eq!(other.save(Settings::default()), Err(Issue::Changed));
    assert_eq!(other.value, Settings::default());
    assert_eq!(t.open().value, expected);
    fs::remove_file(t.file()).unwrap();
    fs::create_dir(t.file()).unwrap();
    assert!(first.save(Settings::default()).is_err());
    assert_eq!(first.value, expected);
    assert!(!fs::read_dir(&t.0)
        .unwrap()
        .flatten()
        .any(|f| f.path().extension().is_some_and(|s| s == "tmp")));
}

#[test]
fn writer_lock_is_released_and_failure_is_retryable() {
    let t = Temp::new("busy");
    let mut store = t.open();
    let guard = fs::File::create_new(t.file().with_extension("lock")).unwrap();
    guard.try_lock().unwrap();
    let changed = Settings {
        theme: "light".into(),
        ..Default::default()
    };
    assert_eq!(store.save(changed.clone()), Err(Issue::Busy));
    assert_eq!(store.value, Settings::default());
    drop(guard);
    store.save(changed.clone()).unwrap();
    assert_eq!(t.open().value, changed);
}

#[test]
fn no_configuration_directory_never_falls_back_to_the_working_directory() {
    let mut missing = Store::open(None);
    assert_eq!(missing.issue, Some(Issue::Unavailable));
    assert_eq!(missing.save(Settings::default()), Err(Issue::Unavailable));
    assert!(!missing.value.show_popup_on_connect);
}

#[test]
fn reload_preview_is_anonymous_and_requires_a_current_token() {
    let t = Temp::new("reload");
    let mut s = t.open();
    let first = s.preview().unwrap();
    assert!(first.missing);
    let data =
        r#"{"bound_device_address":12456451092,"bound_device_name":"secret","theme":"dark"}"#;
    fs::write(t.file(), data).unwrap();
    let preview = s.preview().unwrap();
    let summary = serde_json::to_string(&preview).unwrap();
    assert!(!summary.contains("secret") && !summary.contains("12456451092"));
    assert_eq!(s.value.theme, "system");
    assert!(preview.bound);
    assert_eq!(s.decide(first.token, true), Err(Issue::Changed));
    s.decide(preview.token, true).unwrap();
    assert_eq!(s.value.theme, "dark");
    assert!(s.decide(preview.token, true).is_err());
    assert_eq!(fs::read_to_string(t.file()).unwrap(), data);
}

#[test]
fn repair_archives_the_exact_original_and_is_reversible_before_confirmation() {
    let t = Temp::new("repair");
    fs::write(t.file(), [0, 0xff, 3]).unwrap();
    let mut s = t.open();
    let first = s.preview().unwrap();
    assert!(first.repair && !first.detection && !first.popup);
    assert_eq!(s.decide(first.token, false), Ok(None));
    assert_eq!(fs::read_dir(&t.0).unwrap().count(), 1);
    let next = s.preview().unwrap();
    s.decide(next.token, true).unwrap();
    let backup = fs::read_dir(&t.0)
        .unwrap()
        .flatten()
        .find(|f| f.path().extension().is_some_and(|e| e == "invalid"))
        .unwrap();
    assert_eq!(fs::read(backup.path()).unwrap(), [0, 0xff, 3]);
    assert_eq!(s.issue, None);
    assert_eq!(t.open().value, s.value);
    assert!(!s.value.automatic_ear_detection);
}

#[test]
fn repair_cannot_replace_an_externally_fixed_or_newer_file() {
    let t = Temp::new("race");
    fs::write(t.file(), "{").unwrap();
    let mut s = t.open();
    let pending = s.preview().unwrap();
    fs::write(t.file(), r#"{"schema":2}"#).unwrap();
    assert_eq!(s.decide(pending.token, true), Err(Issue::Changed));
    assert_eq!(s.preview().unwrap_err(), Issue::Newer);
    fs::write(t.file(), "{}").unwrap();
    let valid = s.preview().unwrap();
    assert!(!valid.repair);
    s.decide(valid.token, true).unwrap();
    assert_eq!(s.issue, None);
    assert_eq!(fs::read_to_string(t.file()).unwrap(), "{}");
}
