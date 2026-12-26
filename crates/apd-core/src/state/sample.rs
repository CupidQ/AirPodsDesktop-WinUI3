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

pub(super) enum Record {
    Other,
    Weak(i16),
    Outside,
    Accepted(bool),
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

    pub fn note(&mut self, record: Record, now: Instant) {
        let elapsed = now.saturating_duration_since(self.start).as_secs();
        if elapsed >= SECONDS.into() {
            return;
        }
        let count = match record {
            Record::Other => &mut self.counts.other,
            Record::Weak(rssi) => {
                self.counts.strongest_weak = self.counts.strongest_weak.max(rssi.into());
                &mut self.counts.weak
            }
            Record::Outside => &mut self.counts.outside,
            Record::Accepted(changed) => {
                self.matched_at = Some(elapsed as u32);
                if changed {
                    &mut self.counts.changed
                } else {
                    &mut self.counts.repeated
                }
            }
        };
        *count = count.saturating_add(1);
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::time::Duration;

    #[test]
    fn unattended_window_freezes_before_the_next_record() {
        let t = Instant::now();
        let mut s = Sample::new(t);
        s.note(Record::Accepted(false), t + Duration::from_secs(26));
        let end = t + Duration::from_secs(30);
        s.note(Record::Accepted(true), end);
        assert_eq!(s.snapshot(end).changed, 0);
        assert_eq!(s.snapshot(end).since_match, 4);
        s.note(Record::Outside, end + Duration::from_secs(10));
        assert_eq!(s.snapshot(end), s.snapshot(end + Duration::from_secs(90)));
    }
}
