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
