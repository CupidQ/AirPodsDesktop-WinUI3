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
