//! Voluntary, time-limited observation of the path from Apple records to UI updates.
//! No identifiers, payloads, models or wall-clock times leave the state manager.
use std::time::Instant;

const SECONDS: u32 = 30;

#[repr(C)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub struct ScanSample {
    pub elapsed: u32,
    pub other: u32,
    pub outside: u32,
    pub weak: u32,
    pub repeated: u32,
    pub changed: u32,
    pub strongest_weak: i32,
    pub since_match: i32,
}

pub(crate) struct Sample {
    start: Instant,
    counts: ScanSample,
    matched_at: Option<u32>,
}

impl Sample {
    pub fn new(start: Instant) -> Self {
        Self {
            start,
            counts: ScanSample {
                strongest_weak: i32::MIN,
                since_match: -1,
                ..Default::default()
            },
            matched_at: None,
        }
    }

    pub fn snapshot(&self, now: Instant) -> ScanSample {
        let elapsed = now
            .saturating_duration_since(self.start)
            .as_secs()
            .min(SECONDS.into()) as u32;
        ScanSample {
            elapsed,
            since_match: self
                .matched_at
                .map_or(-1, |at| (elapsed - at.min(elapsed)) as i32),
            ..self.counts
        }
    }
}
