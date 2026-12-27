//! AirPods state manager.
//!
//! AirPods use random non-resolvable BLE addresses, so devices cannot be tracked
//! by address alone. The manager keeps the most recent signal strength from each
//! ear side, merges them into a single [`DeviceState`], and emits updates.
//!
//! Ported from `Source/Core/AirPodsStateManager.cpp` in the original project.

use std::sync::Arc;
use std::time::{Duration, Instant};

use parking_lot::Mutex;

use super::sample::{Record, Sample, ScanSample};
use crate::protocol::airpods::AirPodsPacket;
use crate::protocol::{AirPodsModel, Side};
use crate::state::battery::BatteryState;

/// Per-ear state.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct PodState {
    pub battery: BatteryState,
    pub is_in_ear: bool,
}

impl PodState {
    fn has_low_battery(&self) -> bool {
        self.battery.is_low() && !self.battery.is_charging
    }
}

/// Charging-case state.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct CaseState {
    pub battery: BatteryState,
    pub is_both_pods_in_case: bool,
    pub is_lid_opened: bool,
}

/// Fully merged device snapshot published to the UI.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct DeviceState {
    pub model: AirPodsModel,
    /// Model labels come from the static protocol table, never from the device.
    pub display_name: &'static str,
    pub left: PodState,
    pub right: PodState,
    pub case: CaseState,
    pub rssi: i16,
}

impl DeviceState {
    /// True when both ears report in-ear.
    pub fn is_both_in_ear(&self) -> bool {
        self.left.is_in_ear && self.right.is_in_ear
    }

    /// True when at least one ear reports in-ear.
    pub fn is_any_in_ear(&self) -> bool {
        self.left.is_in_ear || self.right.is_in_ear
    }

    /// True when either battery is low and not charging.
    pub fn has_low_battery(&self) -> bool {
        self.left.has_low_battery() || self.right.has_low_battery()
    }

    /// True when either ear enters the low-battery condition. RSSI and in-ear
    /// changes do not repeat the warning; recovery or charging rearms each ear.
    pub fn has_new_low_battery(&self, previous: Option<&Self>) -> bool {
        (self.left.has_low_battery() && !previous.is_some_and(|old| old.left.has_low_battery()))
            || (self.right.has_low_battery()
                && !previous.is_some_and(|old| old.right.has_low_battery()))
    }
}

/// Snapshot type used on the FFI boundary.
pub type StateSnapshot = DeviceState;

/// Emitted when the merged state changes.
#[derive(Debug, Clone, Copy)]
pub struct UpdateEvent {
    pub old: Option<DeviceState>,
    pub new: DeviceState,
}

/// Higher-level manager notifications (lid toggle, lost, etc.).
#[derive(Debug, Clone)]
pub enum ManagerEvent {
    StateUpdated(UpdateEvent),
    LidToggled { opened: bool },
    BothInEar { in_ear: bool },
    Lost,
    Disconnected,
}

/// Listener callback type.
pub type Listener = Arc<dyn Fn(ManagerEvent) + Send + Sync>;

/// Time-to-live for a single-side advertisement before it is considered stale.
const ADV_TTL: Duration = Duration::from_secs(2);
/// Time without any advertisement before the whole device is considered lost.
const LOST_TIMEOUT: Duration = Duration::from_secs(5);

/// Internal per-side advertisement slot.
#[derive(Debug, Clone)]
struct AdvSlot {
    rssi: i16,
    at: Instant,
}

struct Inner {
    nearby: Option<Box<super::nearby::Nearby>>,
    sample: Option<Box<Sample>>,
    left: Option<AdvSlot>,
    right: Option<AdvSlot>,
    cached: Option<DeviceState>,
    rssi_min: i16,
    latest_address: Option<u64>,
    bound_address: Option<u64>,
    listeners: Arc<Vec<Listener>>,
}

impl Inner {
    fn note(&mut self, record: Record) {
        if let Some(sample) = &mut self.sample {
            sample.note(record, Instant::now());
        }
    }

    fn reset(&mut self) -> Option<Arc<Vec<Listener>>> {
        self.cached.take()?;
        self.left = None;
        self.right = None;
        self.latest_address = None;
        Some(self.listeners.clone())
    }
}

/// Thread-safe state manager.
#[derive(Clone)]
pub struct Manager {
    inner: Arc<Mutex<Inner>>,
}

impl Default for Manager {
    fn default() -> Self {
        Self::new()
    }
}

impl Manager {
    pub fn new() -> Self {
        Manager {
            inner: Arc::new(Mutex::new(Inner {
                nearby: None,
                sample: None,
                left: None,
                right: None,
                cached: None,
                rssi_min: i16::MIN,
                latest_address: None,
                bound_address: None,
                listeners: Arc::default(),
            })),
        }
    }

    pub fn find_nearby(&self, enabled: bool) {
        self.inner.lock().nearby =
            enabled.then(|| Box::new(super::nearby::Nearby::new(Instant::now())));
    }

    pub(crate) fn nearby(&self) -> Option<super::nearby::List> {
        self.inner.lock().nearby.as_mut()?.list(Instant::now())
    }

    pub(crate) fn resolve_candidate(&self, token: u64) -> Option<u64> {
        self.inner
            .lock()
            .nearby
            .as_mut()?
            .resolve(token, Instant::now())
    }

    pub fn sample_broadcasts(&self, enable: bool) {
        self.inner.lock().sample = enable.then(|| Box::new(Sample::new(Instant::now())));
    }

    pub fn sample(&self) -> Option<ScanSample> {
        self.inner
            .lock()
            .sample
            .as_ref()
            .map(|state| state.snapshot(Instant::now()))
    }

    /// Register a state-change listener. Returns a remove-handle index.
    pub fn add_listener(&self, listener: Listener) -> usize {
        let mut g = self.inner.lock();
        Arc::make_mut(&mut g.listeners).push(listener);
        g.listeners.len() - 1
    }

    /// Minimum RSSI required for an advertisement to be accepted.
    pub fn set_rssi_min(&self, rssi_min: i16) {
        let mut state = self.inner.lock();
        if state.rssi_min != rssi_min {
            state.nearby = None;
        }
        state.rssi_min = rssi_min;
    }

    /// Only accept advertisements from a specific Bluetooth address (0 = any).
    pub fn set_bound_address(&self, address: u64) {
        let mut g = self.inner.lock();
        let next = (address != 0).then_some(address);
        if g.bound_address != next {
            g.nearby = None;
            g.bound_address = next;
            // Reset under the same lock so the first new matching packet cannot be cleared.
            let listeners = g.reset();
            drop(g);
            Self::notify_lost(listeners);
        }
    }

    /// Count Apple advertisements for other services without decoding or retaining them.
    pub fn note_other_service(&self) {
        self.inner.lock().note(Record::Other);
    }

    /// Feed a parsed advertisement. Returns an update if the merged state changed.
    pub fn on_advertisement(
        &self,
        packet: AirPodsPacket,
        address: u64,
        rssi: i16,
    ) -> Option<UpdateEvent> {
        let (update, listeners) = {
            let mut g = self.inner.lock();
            if rssi >= g.rssi_min {
                if let Some(list) = g.nearby.as_mut() {
                    list.observe(address, &packet, rssi, Instant::now());
                }
            }
            if g.bound_address.is_some_and(|bound| address != bound) {
                g.note(Record::Outside);
                return None;
            }
            if rssi < g.rssi_min {
                g.note(Record::Weak(rssi));
                return None;
            }

            // Each packet describes both ears. Only the opposite signal needs a TTL.
            // Arrival order also breaks ties on clocks with coarse resolution.
            let now = Instant::now();
            g.latest_address = Some(address);
            let slot = AdvSlot { rssi, at: now };
            let other = match packet.broadcast_side {
                Side::Left => {
                    g.left = Some(slot);
                    &g.right
                }
                Side::Right => {
                    g.right = Some(slot);
                    &g.left
                }
            };
            let signal = other
                .as_ref()
                .filter(|side| now.duration_since(side.at) <= ADV_TTL)
                .map_or(rssi, |side| rssi.max(side.rssi));

            let merged = Self::merge_locked(&g, &packet, signal);
            g.note(Record::Accepted(merged.is_some()));
            let new = merged?;
            let old = g.cached.replace(new);
            (UpdateEvent { old, new }, g.listeners.clone())
        };

        // Snapshot the listeners once, then dispatch outside the lock. No event
        // vector is needed, and only listeners receiving an update need a copy.
        let old = update.old.as_ref();
        let in_ear = update.new.is_both_in_ear();
        let opened = update.new.case.is_lid_opened;
        for listener in listeners.iter() {
            if in_ear != old.is_some_and(DeviceState::is_both_in_ear) {
                listener(ManagerEvent::BothInEar { in_ear });
            }
            if opened != old.is_some_and(|state| state.case.is_lid_opened) {
                listener(ManagerEvent::LidToggled { opened });
            }
            listener(ManagerEvent::StateUpdated(update));
        }
        Some(update)
    }

    /// Mark the device as lost / disconnected and notify listeners.
    pub fn mark_lost(&self) {
        let listeners = self.inner.lock().reset();
        Self::notify_lost(listeners);
    }

    fn notify_lost(listeners: Option<Arc<Vec<Listener>>>) {
        if let Some(listeners) = listeners {
            for listener in listeners.iter() {
                listener(ManagerEvent::Lost);
                listener(ManagerEvent::Disconnected);
            }
        }
    }

    /// Current merged state, if any.
    pub fn current_state(&self) -> Option<DeviceState> {
        self.inner.lock().cached
    }

    /// Latest BLE address; AirPods can rotate this address at any time.
    pub fn current_address(&self) -> Option<u64> {
        self.inner.lock().latest_address
    }

    /// Run a lost-check using the monotonic clock from the UI timer.
    pub fn tick(&self) {
        let mut g = self.inner.lock();
        let now = Instant::now();
        if g.nearby.as_mut().is_some_and(|list| !list.prune(now)) {
            g.nearby = None;
        }
        if [g.left.as_ref(), g.right.as_ref()]
            .into_iter()
            .flatten()
            .any(|slot| now.duration_since(slot.at) <= LOST_TIMEOUT)
        {
            return;
        }
        let listeners = g.reset();
        drop(g);
        Self::notify_lost(listeners);
    }

    /// Return early for an unchanged snapshot before allocating its display name.
    fn merge_locked(g: &Inner, packet: &AirPodsPacket, rssi: i16) -> Option<DeviceState> {
        let left = PodState {
            battery: BatteryState::new(packet.left.battery, packet.left.is_charging),
            is_in_ear: packet.left.is_in_ear,
        };
        let right = PodState {
            battery: BatteryState::new(packet.right.battery, packet.right.is_charging),
            is_in_ear: packet.right.is_in_ear,
        };
        let case = CaseState {
            battery: BatteryState::new(packet.case.battery, packet.case.is_charging),
            is_both_pods_in_case: packet.case.is_both_pods_in_case,
            is_lid_opened: packet.case.is_lid_opened,
        };

        if g.cached.as_ref().is_some_and(|old| {
            old.model == packet.model
                && old.left == left
                && old.right == right
                && old.case == case
                && old.rssi == rssi
        }) {
            return None;
        }

        Some(DeviceState {
            model: packet.model,
            display_name: packet.model.display_name(),
            left,
            right,
            case,
            rssi,
        })
    }
}

/// Convenience: default display name for a model.
pub fn default_display_name(model: AirPodsModel) -> String {
    model.display_name().to_string()
}

// Silence unused warning for Battery re-export used by tests / FFI.
#[allow(unused_imports)]
use crate::protocol::Battery as _BatteryForDocs;

#[cfg(test)]
mod tests {
    use super::*;
    use crate::protocol::airpods::AirPodsPacket;

    fn make_packet(
        side_left: bool,
        left_batt: u8,
        right_batt: u8,
        left_in_ear: bool,
    ) -> AirPodsPacket {
        let mut p = vec![0u8; 27];
        p[0] = 0x07;
        p[1] = 25;
        p[3] = 0x0E;
        p[4] = 0x20;
        let mut status = 0u8;
        if side_left {
            status |= 0b0010_0000;
        }
        // curr in ear
        if left_in_ear == side_left {
            status |= 0b0000_0010;
        }
        p[5] = status;
        // curr/anot nibbles
        let (curr, anot) = if side_left {
            (left_batt, right_batt)
        } else {
            (right_batt, left_batt)
        };
        p[6] = ((anot & 0x0F) << 4) | (curr & 0x0F);
        p[7] = 0x06;
        p[8] = 0x00;
        p[9] = 0x00;
        AirPodsPacket::parse(&p).unwrap()
    }

    #[test]
    fn merge_both_sides() {
        let mgr = Manager::new();

        let _ = mgr.on_advertisement(make_packet(true, 8, 7, true), 0xAA, -50);
        let last = mgr.on_advertisement(make_packet(false, 8, 7, true), 0xBB, -55);

        let st = last.expect("state update").new;
        assert_eq!(st.left.battery.percent, Some(80));
        assert_eq!(st.right.battery.percent, Some(70));
        assert_eq!(st.model, AirPodsModel::AirPodsPro);
    }

    #[test]
    fn rssi_filter() {
        let mgr = Manager::new();
        mgr.set_rssi_min(-60);
        assert!(mgr
            .on_advertisement(make_packet(true, 8, 8, true), 0xAA, -70)
            .is_none());
        assert!(mgr
            .on_advertisement(make_packet(true, 8, 8, true), 0xAA, -40)
            .is_some());
    }

    #[test]
    fn bound_address_filter() {
        let mgr = Manager::new();
        mgr.set_bound_address(0x1234);
        assert!(mgr
            .on_advertisement(make_packet(true, 8, 8, true), 0x9999, -40)
            .is_none());
        assert!(mgr
            .on_advertisement(make_packet(true, 8, 8, true), 0x1234, -40)
            .is_some());
    }

    #[test]
    fn lost_resets_state() {
        let mgr = Manager::new();
        let _ = mgr.on_advertisement(make_packet(true, 8, 8, true), 0xAA, -40);
        assert!(mgr.current_state().is_some());
        mgr.mark_lost();
        assert!(mgr.current_state().is_none());
    }

    #[test]
    fn duplicate_advertisement_refreshes_tracking_without_events() {
        use std::sync::atomic::{AtomicUsize, Ordering};

        let mgr = Manager::new();
        let events = Arc::new(AtomicUsize::new(0));
        let capture = events.clone();
        mgr.add_listener(Arc::new(move |_| {
            capture.fetch_add(1, Ordering::Relaxed);
        }));
        let packet = make_packet(true, 8, 7, true);
        mgr.on_advertisement(packet.clone(), 0xAA, -40);
        events.store(0, Ordering::Relaxed);

        // Simulate silence without making this regression sleep for five seconds.
        mgr.inner.lock().left.as_mut().unwrap().at =
            Instant::now() - LOST_TIMEOUT - Duration::from_secs(1);
        assert!(mgr.on_advertisement(packet.clone(), 0xBB, -40).is_none());
        mgr.tick();
        assert!(mgr.current_state().is_some());
        assert_eq!(mgr.current_address(), Some(0xBB));
        assert_eq!(events.load(Ordering::Relaxed), 0);

        // RSSI remains real-time even when battery values do not change.
        let update = mgr.on_advertisement(packet, 0xBB, -50).unwrap();
        assert_eq!(update.old.unwrap().rssi, -40);
        assert_eq!(update.new.rssi, -50);
        assert_eq!(events.load(Ordering::Relaxed), 1);
    }

    #[test]
    fn freshest_packet_supplies_both_ears_and_case() {
        let mgr = Manager::new();
        mgr.on_advertisement(make_packet(true, 8, 7, true), 0xAA, -40);
        let mut packet = make_packet(false, 6, 5, false);
        packet.case.is_lid_opened = false;
        let update = mgr.on_advertisement(packet, 0xBB, -50).unwrap();
        assert_eq!(update.new.left.battery.percent, Some(60));
        assert_eq!(update.new.right.battery.percent, Some(50));
        assert!(!update.new.left.is_in_ear);
        assert!(!update.new.case.is_lid_opened);
        assert_eq!(update.new.rssi, -40);

        let update = mgr
            .on_advertisement(make_packet(true, 9, 8, true), 0xAA, -60)
            .unwrap();
        assert_eq!(update.new.left.battery.percent, Some(90));
        assert_eq!(update.new.right.battery.percent, Some(80));
        assert!(update.new.left.is_in_ear);
        assert!(update.new.case.is_lid_opened);
        assert_eq!(update.new.rssi, -50);
    }

    #[test]
    fn stale_signal_cannot_mask_new_weak_signal() {
        let mgr = Manager::new();
        mgr.on_advertisement(make_packet(true, 8, 7, true), 0xaa, -35);
        mgr.inner.lock().left.as_mut().unwrap().at -= ADV_TTL + Duration::from_millis(1);
        let update = mgr
            .on_advertisement(make_packet(false, 8, 7, true), 0xbb, -70)
            .unwrap();
        assert_eq!(update.new.rssi, -70);
        assert_eq!(mgr.current_address(), Some(0xbb));
    }

    #[test]
    fn listeners_receive_edges_before_snapshot_and_loss_once() {
        let mgr = Manager::new();
        let recorded = Arc::new(Mutex::new(Vec::new()));
        for id in [1, 2] {
            let events = recorded.clone();
            mgr.add_listener(Arc::new(move |event| {
                let kind = match event {
                    ManagerEvent::BothInEar { in_ear: true } => "wear",
                    ManagerEvent::LidToggled { opened: true } => "open",
                    ManagerEvent::StateUpdated(_) => "state",
                    ManagerEvent::Lost => "lost",
                    ManagerEvent::Disconnected => "disconnect",
                    _ => panic!("unexpected edge"),
                };
                events.lock().push((id, kind));
            }));
        }
        let mut packet = make_packet(true, 8, 7, true);
        packet.right.is_in_ear = true;
        mgr.on_advertisement(packet.clone(), 1, -40);
        mgr.on_advertisement(packet, 2, -50);
        mgr.mark_lost();
        mgr.mark_lost();
        assert_eq!(mgr.current_address(), None);
        for id in [1, 2] {
            let actual: Vec<_> = recorded
                .lock()
                .iter()
                .filter(|e| e.0 == id)
                .map(|e| e.1)
                .collect();
            assert_eq!(
                actual,
                ["wear", "open", "state", "state", "lost", "disconnect"]
            );
        }
    }

    #[test]
    fn low_battery_alerts_are_per_ear_and_rearm_after_recovery() {
        let mut old = DeviceState::default();
        old.left.battery.percent = Some(80);
        old.right.battery.percent = Some(80);
        assert!(!old.has_new_low_battery(None));

        let mut low = old;
        low.left.battery.percent = Some(20);
        assert!(low.has_new_low_battery(Some(&old)));
        assert!(low.has_new_low_battery(None)); // Initial/reconnected low device.

        let mut changed = low;
        changed.rssi = -60;
        changed.left.is_in_ear = true;
        changed.left.battery.percent = Some(10);
        assert!(!changed.has_new_low_battery(Some(&low)));

        old = changed;
        changed.right.battery.percent = Some(20);
        assert!(changed.has_new_low_battery(Some(&old)));

        let mut charging = changed;
        charging.left.battery.is_charging = true;
        charging.right.battery.is_charging = true;
        assert!(!charging.has_low_battery());
        assert!(!charging.has_new_low_battery(Some(&changed)));
        assert!(changed.has_new_low_battery(Some(&charging)));

        let mut recovered = changed;
        recovered.left.battery.percent = Some(30);
        assert!(!recovered.has_new_low_battery(Some(&changed)));
        assert!(changed.has_new_low_battery(Some(&recovered)));

        changed.left.battery.percent = None;
        changed.right.battery.percent = None;
        assert!(!changed.has_low_battery());
        assert!(!changed.has_new_low_battery(Some(&old)));
    }

    #[test]
    fn listeners_can_read_state_and_change_filters_without_deadlock() {
        let mgr = Manager::new();
        let callback_inner = Arc::downgrade(&mgr.inner);
        mgr.add_listener(Arc::new(move |event| {
            let callback_manager = Manager {
                inner: callback_inner.upgrade().unwrap(),
            };
            if matches!(event, ManagerEvent::StateUpdated(_)) {
                assert!(callback_manager.current_state().is_some());
                callback_manager.set_rssi_min(-60);
            }
        }));
        assert!(mgr
            .on_advertisement(make_packet(true, 8, 8, true), 0xAA, -40)
            .is_some());
        assert!(mgr
            .on_advertisement(make_packet(true, 7, 8, true), 0xAA, -70)
            .is_none());
    }

    #[test]
    fn check_filter_precedence_and_unchanged_packets() {
        let m = Manager::new();
        let packet = || make_packet(true, 9, 8, true);
        m.set_bound_address(1);
        m.set_rssi_min(-70);
        assert!(m.sample().is_none());
        m.sample_broadcasts(true);
        m.note_other_service();
        m.on_advertisement(packet(), 2, -99);
        m.on_advertisement(packet(), 1, -80);
        m.on_advertisement(packet(), 1, -72);
        assert!(m.current_state().is_none());
        let raw = m.sample().unwrap();
        assert_eq!(
            (raw.other, raw.outside, raw.weak, raw.strongest_weak),
            (1, 1, 2, -72)
        );
        assert_eq!(raw.since_match, -1);
        assert!(m.on_advertisement(packet(), 1, -70).is_some());
        assert!(m.on_advertisement(packet(), 1, -70).is_none());
        let hit = m.sample().unwrap();
        assert_eq!((hit.changed, hit.repeated), (1, 1));
        assert!(hit.since_match >= 0);
        m.sample_broadcasts(false);
        assert!(m.sample().is_none());
        assert_eq!(m.current_address(), Some(1));
    }

    #[test]
    fn nearby_does_not_change_filters_or_device_state() {
        let m = Manager::new();
        m.set_bound_address(1);
        m.set_rssi_min(-70);
        m.find_nearby(true);
        for (address, rssi) in [(1, -50), (2, -55), (2, -53), (3, -75)] {
            m.on_advertisement(make_packet(true, 4, 7, true), address, rssi);
        }
        let list = m.nearby().unwrap();
        assert_eq!(list.items.len(), 2);
        assert_eq!(m.current_address(), Some(1));
        let token = list.items[1].token;
        assert_eq!(m.resolve_candidate(token), Some(2));
        m.set_rssi_min(-55);
        assert!(m.resolve_candidate(token).is_none() && m.nearby().is_none());
    }
}
