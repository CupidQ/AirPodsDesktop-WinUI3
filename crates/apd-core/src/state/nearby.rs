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

#[cfg(test)]
mod tests {
    use super::*;

    fn record(closed: bool) -> AirPodsPacket {
        let mut raw = [0; 27];
        raw[..5].copy_from_slice(&[7, 25, 0, 0x0E, 0x20]);
        raw[8] = if closed { 8 } else { 0 };
        AirPodsPacket::parse(&raw).unwrap()
    }

    #[test]
    fn identical_models_never_exchange_tokens_or_lid_events() {
        let t = Instant::now();
        let mut list = Nearby::new(t);
        list.observe(1234567890, &record(true), -45, t);
        list.observe(1234567891, &record(true), -55, t);
        let first = list.list(t).unwrap().items[0].token;
        assert!(list.resolve(first, t).is_none());
        list.observe(1234567890, &record(false), -66, t);
        list.observe(1234567891, &record(true), -30, t);
        let view = list.list(t).unwrap();
        assert_eq!(view.items[0].token, first);
        assert!(view.items[0].lid_changed && !view.items[1].lid_changed);
        assert_eq!(list.resolve(first, t), Some(1234567890));
        let json = serde_json::to_string(&view).unwrap();
        for text in ["123456789", "Address", "Battery", "Name", "InEar", "Raw"] {
            assert!(!json.contains(text));
        }
    }

    #[test]
    fn crowded_rooms_and_late_confirmation_are_bounded() {
        let start = Instant::now();
        let mut list = Nearby::new(start);
        for id in 0..99 {
            list.observe(id, &record(true), -44, start);
        }
        let view = list.list(start).unwrap();
        assert_eq!(view.items.len(), CAPACITY);
        list.observe(1, &record(false), -44, start);
        let id = view.items[0].token;
        assert_eq!(list.resolve(id, start), Some(1));
        let stale = start + Duration::from_secs(6);
        assert_eq!(list.resolve(id, stale), None);
        list.observe(1, &record(true), -44, stale);
        assert_ne!(list.list(stale).unwrap().items[0].token, id);
        assert!(list.list(start + WINDOW).is_none());
        assert!(list.records.is_empty());
    }

    #[test]
    fn different_model_on_the_same_address_invalidates_the_old_choice() {
        let t = Instant::now();
        let mut list = Nearby::new(t);
        let mut p = record(true);
        list.observe(77, &p, -40, t);
        list.observe(77, &p, -51, t);
        let token = list.list(t).unwrap().items[0].token;
        p.model = crate::AirPodsModel::AirPodsMax;
        list.observe(77, &p, -42, t);
        assert!(list.resolve(token, t).is_none());
        let records = list.list(t).unwrap();
        assert_eq!(records.items.len(), 1);
        assert_eq!(records.items[0].seen, 1);
    }
}
