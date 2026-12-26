//! Opt-in, bounded view of advertising sources. An address is not a device identity.
//! Do not persist any of these observations or attempt to follow address rotations.
use crate::protocol::AirPodsPacket;
use std::time::{Duration, Instant};

const WINDOW: Duration = Duration::from_secs(30);
const FRESH: Duration = Duration::from_secs(5);
const CAPACITY: usize = 8;

#[derive(Clone, serde::Serialize)]
#[serde(rename_all = "PascalCase")]
pub(crate) struct Candidate {
    pub token: u64,
    pub model: u32,
    pub signal: i16,
    pub opened: bool,
    pub lid_changed: bool,
    pub seen: u32,
}

#[derive(serde::Serialize)]
#[serde(rename_all = "PascalCase")]
pub(crate) struct List {
    pub remaining: u64,
    pub items: Vec<Candidate>,
}

struct Source {
    address: u64,
    last: Instant,
    item: Candidate,
}

pub(super) struct Nearby {
    start: Instant,
    records: Vec<Source>,
}

impl Nearby {
    pub fn new(start: Instant) -> Self {
        Self {
            start,
            records: Vec::with_capacity(CAPACITY),
        }
    }

    pub fn prune(&mut self, now: Instant) -> bool {
        if now.saturating_duration_since(self.start) >= WINDOW {
            self.records.clear();
            return false;
        }
        self.records
            .retain(|s| now.saturating_duration_since(s.last) <= FRESH);
        true
    }

    pub fn observe(&mut self, address: u64, packet: &AirPodsPacket, signal: i16, now: Instant) {
        if !self.prune(now) || !(1..=0xFFFF_FFFF_FFFF).contains(&address) {
            return;
        }
        let model = packet.model.as_ffi();
        let opened = packet.case.is_lid_opened;
        if let Some(source) = self.records.iter_mut().find(|v| v.address == address) {
            if source.item.model == model {
                source.item.seen = source.item.seen.saturating_add(1);
                source.item.signal = signal;
                source.item.lid_changed |= source.item.opened != opened;
                source.item.opened = opened;
                source.last = now;
                return;
            }
            self.records.retain(|s| s.address != address);
        }
        if self.records.len() == CAPACITY {
            return;
        }
        static NEXT: std::sync::atomic::AtomicU64 = std::sync::atomic::AtomicU64::new(1);
        let token = NEXT.fetch_add(1, std::sync::atomic::Ordering::Relaxed);
        self.records.push(Source {
            address,
            last: now,
            item: Candidate {
                token,
                model,
                signal,
                opened,
                lid_changed: false,
                seen: 1,
            },
        });
    }

    pub fn list(&mut self, now: Instant) -> Option<List> {
        if !self.prune(now) {
            return None;
        }
        Some(List {
            remaining: WINDOW
                .as_secs()
                .saturating_sub(now.saturating_duration_since(self.start).as_secs()),
            items: self.records.iter().map(|v| v.item.clone()).collect(),
        })
    }

    pub fn resolve(&mut self, token: u64, now: Instant) -> Option<u64> {
        if !self.prune(now) {
            return None;
        }
        self.records
            .iter()
            .find(|s| s.item.token == token && s.item.seen >= 2)
            .map(|s| s.address)
    }
}
