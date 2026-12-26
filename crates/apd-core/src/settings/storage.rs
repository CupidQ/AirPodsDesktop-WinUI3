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
    serde_json::from_slice(bytes.strip_prefix(&[239, 187, 191]).unwrap_or(bytes))
        .map_err(|_| Issue::Invalid)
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
