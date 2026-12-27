//! Persistent application settings.
//!
//! Stored as JSON in `%APPDATA%\AirPodsDesktop\settings.json`, matching the
//! spirit of the original `Core::Settings` module.

mod storage;
use std::path::PathBuf;
pub use storage::Issue;

use parking_lot::Mutex;
use serde::{Deserialize, Serialize};

#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
#[serde(default)]
pub struct Settings {
    /// Only accept advertisements with RSSI ≥ this value.
    pub rssi_min: i16,
    /// Bound Bluetooth address (0 = auto / any).
    pub bound_device_address: u64,
    /// Friendly name override for the bound device.
    pub bound_device_name: String,
    /// Pause media when both pods leave the ear / resume when inserted.
    pub automatic_ear_detection: bool,
    /// Enable low-latency audio profile switching (best-effort).
    pub low_audio_latency: bool,
    /// Launch at user login.
    pub auto_start: bool,
    /// UI theme: "system" | "light" | "dark"
    pub theme: String,
    /// Language tag, e.g. "en-US", "zh-CN".
    pub language: String,
    /// Show battery popup when lid is opened / device connected.
    pub show_popup_on_connect: bool,
}

impl Default for Settings {
    fn default() -> Self {
        Settings {
            rssi_min: -80,
            bound_device_address: 0,
            bound_device_name: String::new(),
            automatic_ear_detection: true,
            low_audio_latency: false,
            auto_start: false,
            theme: "system".into(),
            language: String::new(),
            show_popup_on_connect: true,
        }
    }
}

impl Settings {
    pub fn config_dir() -> Option<PathBuf> {
        std::env::var_os("APPDATA")
            .map(PathBuf::from)
            .filter(|path| path.is_absolute())
            .map(|path| path.join("AirPodsDesktop"))
    }

    pub fn config_path() -> Option<PathBuf> {
        Self::config_dir().map(|d| d.join("settings.json"))
    }

    /// Use defaults only on first run. Suppress automatic actions on unreadable settings.
    pub fn load() -> Settings {
        SettingsStore::new().get()
    }

    /// Save settings to disk. Creates the config directory when needed.
    pub fn save(&self) -> std::io::Result<()> {
        SettingsStore::new()
            .replace(self.clone())
            .map(|_| ())
            .map_err(|issue| std::io::Error::other(format!("settings save failed: {issue:?}")))
    }
}

/// Only the settings a user can review, excluding Bluetooth addresses and names.
#[derive(Debug, Serialize)]
#[serde(rename_all = "PascalCase")]
pub struct Preview {
    pub token: u64,
    pub repair: bool,
    pub missing: bool,
    pub minimum: i16,
    pub bound: bool,
    pub detection: bool,
    pub popup: bool,
    pub theme: String,
}

/// Shared live settings handle.
#[derive(Clone)]
pub struct SettingsStore {
    inner: std::sync::Arc<Mutex<storage::Store>>,
}

impl Default for SettingsStore {
    fn default() -> Self {
        Self::new()
    }
}

impl SettingsStore {
    pub fn new() -> Self {
        SettingsStore {
            inner: std::sync::Arc::new(Mutex::new(storage::Store::open(Settings::config_path()))),
        }
    }

    pub fn get(&self) -> Settings {
        self.inner.lock().value.clone()
    }

    pub fn issue(&self) -> Option<Issue> {
        self.inner.lock().issue
    }

    pub fn update<F: FnOnce(&mut Settings)>(&self, f: F) -> Result<Settings, Issue> {
        let mut state = self.inner.lock();
        let mut next = state.value.clone();
        f(&mut next);
        state.save(next)
    }

    pub fn preview(&self) -> Result<Preview, Issue> {
        self.inner.lock().preview()
    }

    pub fn decide(&self, token: u64, apply: bool) -> Result<Option<Settings>, Issue> {
        self.inner.lock().decide(token, apply)
    }

    pub fn replace(&self, settings: Settings) -> Result<Settings, Issue> {
        self.inner.lock().save(settings)
    }
}

#[cfg(test)]
#[path = "tests.rs"]
mod persistence;

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn default_settings() {
        let s = Settings::default();
        assert_eq!(s.rssi_min, -80);
        assert!(s.automatic_ear_detection);
        assert_eq!(s.theme, "system");
    }

    #[test]
    fn serde_roundtrip() {
        let s = Settings {
            rssi_min: -60,
            theme: "dark".into(),
            ..Settings::default()
        };
        let json = serde_json::to_string(&s).unwrap();
        let back: Settings = serde_json::from_str(&json).unwrap();
        assert_eq!(s, back);
    }
}
