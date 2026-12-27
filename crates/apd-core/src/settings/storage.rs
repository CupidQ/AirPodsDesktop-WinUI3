//! Transactional persistence used by both themes and scanner settings.
use super::Settings;
use std::fs::{self, File, OpenOptions};
use std::io::{self, Read, Write};
use std::path::{Path, PathBuf};

const LIMIT: usize = 1024 * 1024;

#[repr(i32)]
#[derive(Debug, Copy, Clone, PartialEq, Eq)]
pub enum Issue {
    Unavailable = -10,
    Invalid = -11,
    Changed = -12,
    Busy = -13,
    Newer = -14,
    TooLarge = -15,
}

impl From<io::Error> for Issue {
    fn from(_: io::Error) -> Self {
        Self::Unavailable
    }
}

pub(super) fn read(path: &Path) -> Result<Option<Vec<u8>>, Issue> {
    let file = match File::open(path) {
        Err(e) if e.kind() == io::ErrorKind::NotFound => return Ok(None),
        other => other?,
    };
    let mut bytes = Vec::new();
    file.take((LIMIT + 1) as u64).read_to_end(&mut bytes)?;
    if bytes.len() > LIMIT {
        return Err(Issue::TooLarge);
    }
    Ok(Some(bytes))
}

pub(super) fn decode(bytes: &[u8]) -> Result<Settings, Issue> {
    let bytes = bytes.strip_prefix(&[239, 187, 191]).unwrap_or(bytes);
    let doc: serde_json::Value = serde_json::from_slice(bytes).map_err(|_| Issue::Invalid)?;
    if !doc.is_object() {
        return Err(Issue::Invalid);
    }
    if let Some(version) = doc.get("schema") {
        match version.as_u64() {
            Some(1) => {}
            Some(2..) => return Err(Issue::Newer),
            _ => return Err(Issue::Invalid),
        }
    }
    let settings: Settings = serde_json::from_slice(bytes).map_err(|_| Issue::Invalid)?;
    validate(&settings)?;
    Ok(settings)
}

pub(super) fn write(path: &Path, bytes: &[u8]) -> io::Result<()> {
    if bytes.len() > LIMIT {
        return Err(io::ErrorKind::InvalidData.into());
    }
    if let Some(directory) = path.parent() {
        fs::create_dir_all(directory)?;
    }
    static NEXT: std::sync::atomic::AtomicU64 = std::sync::atomic::AtomicU64::new(0);
    let id = NEXT.fetch_add(1, std::sync::atomic::Ordering::Relaxed);
    let temp = path.with_extension(format!("{}.{id}.tmp", std::process::id()));
    let mut file = File::create_new(&temp)?;
    let result = (|| {
        file.write_all(bytes)?;
        file.sync_all()?;
        drop(file);
        fs::rename(&temp, path)
    })();
    if result.is_err() {
        let _ = fs::remove_file(temp);
    }
    result
}

struct Pending {
    token: u64,
    original: Option<Vec<u8>>,
    repair: bool,
    next: Settings,
}

pub(super) struct Store {
    pending: Option<Pending>,
    path: Option<PathBuf>,
    bytes: Option<Vec<u8>>,
    pub value: Settings,
    pub issue: Option<Issue>,
}

impl Store {
    pub fn open(path: Option<PathBuf>) -> Self {
        let mut state = Store {
            pending: None,
            path,
            bytes: None,
            value: Settings::default(),
            issue: None,
        };
        let result = (|| {
            state.bytes = read(state.path.as_deref().ok_or(Issue::Unavailable)?)?;
            if let Some(bytes) = state.bytes.as_deref() {
                state.value = decode(bytes)?;
            }
            Ok(())
        })();
        state.issue = result.err();
        if state.issue.is_some() {
            state.value.automatic_ear_detection = false;
            state.value.show_popup_on_connect = false;
        }
        state
    }

    /// Inspect the file but keep the live value and scanner policy unchanged.
    pub fn preview(&mut self) -> Result<super::Preview, Issue> {
        self.pending = None;
        let path = self.path.as_deref().ok_or(Issue::Unavailable)?;
        let original = read(path)?;
        let mut repair = false;
        let next = match original.as_deref().map(decode).transpose() {
            Ok(Some(s)) => s,
            Ok(None) => Settings::default(),
            Err(Issue::Invalid) => {
                repair = true;
                Settings {
                    automatic_ear_detection: false,
                    show_popup_on_connect: false,
                    ..Settings::default()
                }
            }
            Err(e) => return Err(e),
        };
        static NEXT: std::sync::atomic::AtomicU64 = std::sync::atomic::AtomicU64::new(1);
        let token = NEXT.fetch_add(1, std::sync::atomic::Ordering::Relaxed);
        let info = super::Preview {
            token,
            repair,
            missing: original.is_none(),
            minimum: next.rssi_min,
            bound: next.bound_device_address != 0,
            detection: next.automatic_ear_detection,
            popup: next.show_popup_on_connect,
            theme: next.theme.clone(),
        };
        self.pending = Some(Pending {
            token,
            original,
            repair,
            next,
        });
        Ok(info)
    }

    pub fn decide(&mut self, token: u64, apply: bool) -> Result<Option<Settings>, Issue> {
        if self.pending.as_ref().is_none_or(|p| p.token != token) {
            return Err(Issue::Changed);
        }
        let Some(pending) = self.pending.take() else {
            return Err(Issue::Changed);
        };
        if !apply {
            return Ok(None);
        }
        let path = self.path.as_deref().ok_or(Issue::Unavailable)?;
        if let Some(directory) = path.parent() {
            fs::create_dir_all(directory)?;
        }
        let _guard = lock(path)?;
        if read(path)? != pending.original {
            return Err(Issue::Changed);
        }
        self.bytes = if pending.repair {
            let original = pending.original.as_deref().ok_or(Issue::Changed)?;
            let fresh = encode(&pending.next, None)?;
            archive(path, original)?;
            write(path, &fresh)?;
            Some(fresh)
        } else {
            pending.original
        };
        self.value = pending.next;
        self.issue = None;
        Ok(Some(self.value.clone()))
    }

    pub fn save(&mut self, next: Settings) -> Result<Settings, Issue> {
        self.pending = None;
        if let Some(problem) = self.issue {
            return Err(problem);
        }
        validate(&next)?;
        let path = self.path.as_deref().ok_or(Issue::Unavailable)?;
        if let Some(directory) = path.parent() {
            fs::create_dir_all(directory)?;
        }
        let _guard = lock(path)?;
        if read(path)? != self.bytes {
            self.issue = Some(Issue::Changed);
            return Err(Issue::Changed);
        }
        if next == self.value {
            return Ok(next);
        }
        let data = encode(&next, self.bytes.as_deref())?;
        if data.len() > LIMIT {
            return Err(Issue::TooLarge);
        }
        write(path, &data)?;
        self.bytes = Some(data);
        self.value = next;
        Ok(self.value.clone())
    }
}

fn lock(path: &Path) -> Result<File, Issue> {
    let file = OpenOptions::new()
        .read(true)
        .write(true)
        .create(true)
        .truncate(false)
        .open(path.with_extension("lock"))?;
    file.try_lock().map_err(|error| match error {
        std::fs::TryLockError::WouldBlock => Issue::Busy,
        std::fs::TryLockError::Error(_) => Issue::Unavailable,
    })?;
    Ok(file)
}

fn encode(value: &Settings, previous: Option<&[u8]>) -> Result<Vec<u8>, Issue> {
    let mut fields = serde_json::to_value(value).map_err(|_| Issue::Invalid)?;
    if let Some(previous) = previous {
        let old: serde_json::Value =
            serde_json::from_slice(previous.strip_prefix(&[239, 187, 191]).unwrap_or(previous))
                .map_err(|_| Issue::Invalid)?;
        if let (Some(old), Some(new)) = (old.as_object(), fields.as_object_mut()) {
            for (name, value) in old {
                new.entry(name).or_insert_with(|| value.clone());
            }
        }
    }
    serde_json::to_vec_pretty(&fields).map_err(|_| Issue::Invalid)
}

pub(super) fn validate(value: &Settings) -> Result<(), Issue> {
    if !(-127..=20).contains(&value.rssi_min)
        || value.bound_device_address > 0xFFFF_FFFF_FFFF
        || !matches!(value.theme.as_str(), "light" | "dark" | "system")
    {
        return Err(Issue::Invalid);
    }
    Ok(())
}

fn archive(path: &Path, contents: &[u8]) -> Result<(), Issue> {
    let stamp = std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .map_err(|_| Issue::Unavailable)?
        .as_nanos();
    let backup = path.with_extension(format!("{stamp}.invalid"));
    let mut file = File::create_new(&backup)?;
    if file
        .write_all(contents)
        .and_then(|_| file.sync_all())
        .is_err()
    {
        drop(file);
        let _ = fs::remove_file(&backup);
        return Err(Issue::Unavailable);
    }
    Ok(())
}
