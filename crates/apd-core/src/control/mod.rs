//! Optional active AirPods control through an already installed MagicAAP driver.
//! Passive BLE advertisements and this paired-device channel stay independent.
#![cfg_attr(not(any(windows, test)), allow(dead_code))]

mod ffi;
pub mod protocol;
mod volume;
#[cfg(windows)]
mod windows;

use once_cell::sync::Lazy;
use parking_lot::Mutex;
use protocol::{Command, Decoder, Field, Values};
use serde::Serialize;
use std::sync::{
    atomic::{AtomicBool, AtomicU64, Ordering},
    mpsc, Arc,
};
use std::thread::JoinHandle;
use std::time::{Duration, Instant};

// Opaque, process-local identities. Reopening the same path is a new session.
static NEXT_ID: AtomicU64 = AtomicU64::new(1);
fn next_id() -> u64 {
    NEXT_ID.fetch_add(1, Ordering::Relaxed)
}

const ACK_TIMEOUT: Duration = Duration::from_secs(3);
const QUEUE_BUDGET: Duration = Duration::from_millis(1500);
const READ_INTERVAL: Duration = Duration::from_millis(200);

#[derive(Clone, Debug, PartialEq, Eq, Serialize)]
pub struct Endpoint {
    pub path: String,
    pub name: String,
    pub product_id: Option<u16>,
}

impl Endpoint {
    pub fn supports_adaptive(&self) -> bool {
        matches!(
            self.product_id,
            Some(0x2014 | 0x2024 | 0x2027 | 0x201b | 0x2030 | 0x2036 | 0x202d)
        )
    }
}

#[derive(Clone, Debug, Serialize)]
pub struct Snapshot {
    pub connection_id: u64,
    pub revision: u64,
    pub phase: &'static str,
    pub device: Option<Endpoint>,
    #[serde(flatten)]
    pub values: Values,
    pub adaptive_supported: bool,
    pub duck_enabled: bool,
    pub volume_message: Option<String>,
    pub message: String,
}

impl Default for Snapshot {
    fn default() -> Self {
        Self {
            phase: "disconnected",
            connection_id: 0,
            revision: 0,
            device: None,
            values: Values::default(),
            adaptive_supported: false,
            duck_enabled: false,
            volume_message: None,
            message: "请选择已配对的耳机并连接控制通道".into(),
        }
    }
}

impl Snapshot {
    fn fail(&mut self, error: &str) {
        *self = Self {
            phase: "error",
            device: self.device.take(),
            message: error.to_owned(),
            ..Self::default()
        };
    }
}

trait Transport {
    fn write(&mut self, packet: &[u8]) -> Result<(), String>;
    /// None is a timeout; an empty packet is a disconnected device.
    fn read(&mut self, timeout: Duration) -> Result<Option<Vec<u8>>, String>;
    fn duck(&mut self, _enabled: bool) -> Result<(), String> {
        Ok(())
    }
}

struct Request {
    expected: Option<u64>,
    expires: Instant,
    command: Command,
    reply: mpsc::Sender<Result<(), String>>,
}
struct Session {
    commands: mpsc::SyncSender<Request>,
    stop: Arc<AtomicBool>,
    thread: JoinHandle<()>,
}

pub struct ControlHub {
    session: Mutex<Option<Session>>,
    state: Arc<Mutex<Snapshot>>,
}

pub static CONTROL: Lazy<ControlHub> = Lazy::new(|| ControlHub {
    session: Mutex::new(None),
    state: Arc::new(Mutex::new(Snapshot::default())),
});

pub fn endpoints() -> Result<Vec<Endpoint>, String> {
    #[cfg(windows)]
    {
        windows::endpoints()
    }
    #[cfg(not(windows))]
    {
        Err("耳机控制仅支持 Windows 与已安装的 MagicAAP 驱动".into())
    }
}

impl ControlHub {
    pub fn snapshot(&self) -> Snapshot {
        self.state.lock().clone()
    }

    /// Call on a worker thread: device open, handshake and old session teardown may wait.
    pub fn connect(&self, path: &str) -> Result<(), String> {
        let endpoint = endpoints()?
            .into_iter()
            .find(|e| e.path == path)
            .ok_or("所选控制设备已不可用，请刷新设备列表")?;
        let mut session = self.session.lock();
        Self::stop(session.take());
        *self.state.lock() = Snapshot {
            phase: "connecting",
            connection_id: next_id(),
            revision: next_id(),
            adaptive_supported: endpoint.supports_adaptive(),
            device: Some(endpoint.clone()),
            message: "正在连接耳机控制通道…".into(),
            ..Snapshot::default()
        };
        self.start(endpoint, &mut session)
    }

    #[cfg(windows)]
    fn start(&self, endpoint: Endpoint, session: &mut Option<Session>) -> Result<(), String> {
        let state = Arc::clone(&self.state);
        let (tx, rx) = mpsc::sync_channel(8);
        let (ready_tx, ready_rx) = mpsc::channel();
        let stop = Arc::new(AtomicBool::new(false));
        let worker_stop = Arc::clone(&stop);
        let thread = std::thread::Builder::new()
            .name("apd-aap-control".into())
            .spawn(move || {
                let result = std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| {
                    match windows::Device::open(&endpoint.path) {
                        Ok(mut device) => run(&mut device, &state, &worker_stop, rx, &ready_tx),
                        Err(error) => Err(error),
                    }
                }))
                .unwrap_or_else(|_| Err("控制线程发生内部错误，请重新连接".into()));
                if let Err(error) = result {
                    state.lock().fail(&error);
                    let _ = ready_tx.send(Err(error));
                }
            })
            .map_err(|e| {
                let error = format!("无法启动控制线程: {e}");
                self.state.lock().fail(&error);
                error
            })?;
        let result = ready_rx
            .recv_timeout(Duration::from_secs(8))
            .unwrap_or_else(|_| Err("连接控制通道超时，请检查耳机连接和驱动".into()));
        if let Err(error) = &result {
            stop.store(true, Ordering::Release);
            let _ = thread.join();
            self.state.lock().fail(error);
        } else {
            *session = Some(Session {
                commands: tx,
                stop,
                thread,
            });
        }
        result
    }

    #[cfg(not(windows))]
    fn start(&self, _endpoint: Endpoint, _session: &mut Option<Session>) -> Result<(), String> {
        Err("耳机控制仅支持 Windows".into())
    }

    pub fn disconnect(&self) {
        let mut session = self.session.lock();
        Self::stop(session.take());
        *self.state.lock() = Snapshot::default();
    }

    fn stop(session: Option<Session>) {
        if let Some(session) = session {
            session.stop.store(true, Ordering::Release);
            let _ = session.thread.join();
        }
    }

    pub fn set(&self, setting: u32, value: u32) -> Result<(), String> {
        self.submit(setting, value, None)
    }

    fn submit(&self, setting: u32, value: u32, expected: Option<u64>) -> Result<(), String> {
        let command = Command::from_ui(setting, value)?;
        let (reply, receive) = mpsc::channel();
        {
            // Only lock long enough to select the current queue. Disconnect must
            // be able to signal the worker while a caller waits for confirmation.
            let guard = self.session.lock();
            let session = guard.as_ref().ok_or("请先连接耳机控制通道")?;
            session
                .commands
                .try_send(Request {
                    expected,
                    expires: Instant::now() + QUEUE_BUDGET,
                    command,
                    reply,
                })
                .map_err(|e| match e {
                    mpsc::TrySendError::Full(_) => "控制通道忙，请稍后重试",
                    mpsc::TrySendError::Disconnected(_) => "耳机控制连接已断开，请重新连接",
                })?;
        }
        receive
            .recv_timeout(Duration::from_secs(6))
            .map_err(|e| match e {
                mpsc::RecvTimeoutError::Timeout => "等待耳机确认超时",
                mpsc::RecvTimeoutError::Disconnected => "耳机控制操作已中断",
            })?
    }

    fn enable_duck(&self, revision: u64) -> Result<(), String> {
        let mut s = self.state.lock();
        if s.phase != "connected"
            || s.revision != revision
            || s.values.conversation_awareness != Some(true)
        {
            return Err("请确认当前耳机已开启对话感知后重试".into());
        }
        s.duck_enabled = true;
        Ok(())
    }

    pub fn set_duck_enabled(&self, enabled: bool) {
        self.state.lock().duck_enabled = enabled;
    }
}

fn product_id(path: &str) -> Option<u16> {
    let path = path.to_ascii_lowercase();
    let start = path.find("pid&")? + 4;
    u16::from_str_radix(path.get(start..start + 4)?, 16).ok()
}

fn ensure_running(stop: &AtomicBool) -> Result<(), String> {
    if stop.load(Ordering::Acquire) {
        Err("控制操作已取消".into())
    } else {
        Ok(())
    }
}

fn run(
    device: &mut impl Transport,
    state: &Mutex<Snapshot>,
    stop: &AtomicBool,
    commands: mpsc::Receiver<Request>,
    ready: &mpsc::Sender<Result<(), String>>,
) -> Result<(), String> {
    let mut decoder = Decoder::default();
    ensure_running(stop)?;
    device.write(&protocol::HANDSHAKE)?;
    let deadline = Instant::now() + ACK_TIMEOUT;
    let mut handshake = Vec::new();
    loop {
        if stop.load(Ordering::Acquire) {
            return Err("连接已取消".into());
        }
        if Instant::now() >= deadline {
            return Err("耳机未确认控制握手，请检查 MagicAAP 驱动及蓝牙连接".into());
        }
        if let Some(data) = device.read(READ_INTERVAL)? {
            if data.is_empty() {
                return Err("耳机控制连接已断开".into());
            }
            apply_data(state, &mut decoder, &data);
            handshake.extend_from_slice(&data);
            if handshake.windows(4).any(|w| w == protocol::HANDSHAKE_ACK) {
                break;
            }
            // Retain only a split handshake prefix, not unrelated traffic.
            let keep = handshake.len().min(3);
            handshake.drain(..handshake.len() - keep);
        }
    }
    ensure_running(stop)?;
    device.write(&protocol::NOTIFICATIONS)?;
    ensure_running(stop)?;
    device.write(&protocol::FEATURES)?;
    ensure_running(stop)?;
    {
        let mut state = state.lock();
        state.phase = "connected";
        state.message = "控制通道已连接，等待耳机回传设置".into();
    }
    let _ = ready.send(Ok(()));
    while !stop.load(Ordering::Acquire) {
        if let Ok(request) = commands.try_recv() {
            let result = if request
                .expected
                .is_some_and(|expected| expected != state.lock().revision)
            {
                // This worker is the only writer of confirmed hardware settings.
                Err("耳机连接或设置已变化，请核对当前状态后重试".into())
            } else if Instant::now() >= request.expires {
                Err("控制操作排队超时，请重新选择".into())
            } else {
                apply_command(device, state, stop, &mut decoder, request.command)
            };
            let _ = request.reply.send(result);
        }
        if stop.load(Ordering::Acquire) {
            break;
        }
        read_updates(device, state, &mut decoder, stop)?;
    }
    // Windows transport also restores a captured ducked volume on Drop.
    device.duck(false)?;
    Ok(())
}

fn apply_data(state: &Mutex<Snapshot>, decoder: &mut Decoder, data: &[u8]) {
    let mut snapshot = state.lock();
    for notification in decoder.feed(data) {
        if let protocol::Notification::Control(command) = notification {
            if !snapshot.values.matches(command) {
                snapshot.revision = next_id();
            }
        }
        snapshot.values.apply(notification);
    }
    if snapshot.values.listening_mode == Some(4) {
        snapshot.adaptive_supported = true;
    }
    if snapshot.phase == "connected"
        && (snapshot.values.listening_mode.is_some()
            || snapshot.values.conversation_awareness.is_some()
            || snapshot.values.one_ear_anc.is_some())
    {
        snapshot.message = "控制通道已连接".into();
    }
}

fn read_updates(
    device: &mut impl Transport,
    state: &Mutex<Snapshot>,
    decoder: &mut Decoder,
    stop: &AtomicBool,
) -> Result<(), String> {
    if let Some(data) = device.read(READ_INTERVAL)? {
        if data.is_empty() {
            return Err("耳机控制连接已断开，请重新连接".into());
        }
        apply_data(state, decoder, &data);
    }
    if stop.load(Ordering::Acquire) {
        return Ok(());
    }
    let duck = {
        let s = state.lock();
        s.duck_enabled
            && s.values.conversation_awareness == Some(true)
            && s.values.speaking == Some(true)
    };
    let result = device.duck(duck);
    state.lock().volume_message = result.err();
    Ok(())
}

fn validate(snapshot: &Snapshot, command: Command) -> Result<(), String> {
    if snapshot.phase != "connected" {
        return Err("耳机控制通道未连接".into());
    }
    if !snapshot.values.has(command.field) {
        return Err("耳机尚未回传此设置，或不支持此功能".into());
    }
    if command.field == Field::ListeningMode && command.value == 4 && !snapshot.adaptive_supported {
        return Err("尚未确认此耳机支持自适应模式".into());
    }
    Ok(())
}

fn apply_command(
    device: &mut impl Transport,
    state: &Mutex<Snapshot>,
    stop: &AtomicBool,
    decoder: &mut Decoder,
    command: Command,
) -> Result<(), String> {
    {
        let snapshot = state.lock();
        validate(&snapshot, command)?;
        if snapshot.values.matches(command) {
            return Ok(());
        }
    }
    ensure_running(stop)?;
    device.write(&command.packet())?;
    let deadline = Instant::now() + ACK_TIMEOUT;
    while Instant::now() < deadline {
        if stop.load(Ordering::Acquire) {
            return Err("控制操作已取消".into());
        }
        read_updates(device, state, decoder, stop)?;
        ensure_running(stop)?;
        if state.lock().values.matches(command) {
            return Ok(());
        }
    }
    Err("指令已发送，但耳机未回传确认；显示值保持最后确认的状态".into())
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::collections::VecDeque;

    #[derive(Default)]
    struct Fake {
        writes: Vec<Vec<u8>>,
        reads: VecDeque<Vec<u8>>,
        fail_write: bool,
        stop_on_empty: Option<Arc<AtomicBool>>,
        stop_after_write: Option<(usize, Arc<AtomicBool>)>,
        duck_calls: Vec<bool>,
    }
    impl Transport for Fake {
        fn write(&mut self, p: &[u8]) -> Result<(), String> {
            if self.fail_write {
                return Err("write failed".into());
            }
            self.writes.push(p.to_vec());
            if let Some((count, stop)) = &self.stop_after_write {
                if self.writes.len() == *count {
                    stop.store(true, Ordering::Release);
                }
            }
            Ok(())
        }
        fn read(&mut self, _: Duration) -> Result<Option<Vec<u8>>, String> {
            let data = self.reads.pop_front();
            if data.is_none() {
                if let Some(stop) = &self.stop_on_empty {
                    stop.store(true, Ordering::Release);
                } else {
                    std::thread::sleep(READ_INTERVAL);
                }
            }
            Ok(data)
        }
        fn duck(&mut self, enabled: bool) -> Result<(), String> {
            self.duck_calls.push(enabled);
            Ok(())
        }
    }
    fn connected() -> Mutex<Snapshot> {
        Mutex::new(Snapshot {
            phase: "connected",
            values: Values {
                listening_mode: Some(2),
                ..Values::default()
            },
            ..Snapshot::default()
        })
    }

    #[test]
    fn unsupported_settings_and_adaptive_are_rejected_before_writing() {
        let s = connected();
        let mut fake = Fake::default();
        let mut d = Decoder::default();
        for command in [
            Command::from_ui(1, 1).unwrap(),
            Command::from_ui(0, 4).unwrap(),
        ] {
            assert!(
                apply_command(&mut fake, &s, &AtomicBool::new(false), &mut d, command).is_err()
            );
        }
        assert!(fake.writes.is_empty());
    }

    #[test]
    fn setting_changes_only_after_matching_device_notification() {
        let s = connected();
        let command = Command::from_ui(0, 3).unwrap();
        let mut fake = Fake {
            reads: VecDeque::from([command.packet().to_vec()]),
            ..Fake::default()
        };
        apply_command(
            &mut fake,
            &s,
            &AtomicBool::new(false),
            &mut Decoder::default(),
            command,
        )
        .unwrap();
        assert_eq!(s.lock().values.listening_mode, Some(3));
        assert_eq!(fake.writes, [command.packet()]);
    }

    #[test]
    fn failed_write_and_cancellation_preserve_confirmed_value() {
        let s = connected();
        let command = Command::from_ui(0, 3).unwrap();
        let mut d = Decoder::default();
        let mut fake = Fake {
            fail_write: true,
            ..Fake::default()
        };
        assert!(apply_command(&mut fake, &s, &AtomicBool::new(false), &mut d, command).is_err());
        fake.fail_write = false;
        assert!(apply_command(&mut fake, &s, &AtomicBool::new(true), &mut d, command).is_err());
        assert!(fake.writes.is_empty());
        assert_eq!(s.lock().values.listening_mode, Some(2));
    }

    #[test]
    fn reconnect_state_resets_capabilities_and_values() {
        let s = connected();
        s.lock().values.conversation_awareness = Some(true);
        *s.lock() = Snapshot::default();
        assert_eq!(s.lock().values, Values::default());
        assert!(!s.lock().adaptive_supported);
        assert!(!s.lock().duck_enabled);
    }

    #[test]
    fn product_identity_is_taken_from_driver_not_random_ble_address() {
        assert_eq!(
            product_id("BTHENUM#VID&0001004C_PID&2027#DEVICE"),
            Some(0x2027)
        );
        assert_eq!(product_id("BTHENUM#pid&nope"), None);
        assert_eq!(product_id("BTHENUM#pid&20"), None);
        let endpoint = Endpoint {
            path: String::new(),
            name: String::new(),
            product_id: Some(0x2027),
        };
        assert!(endpoint.supports_adaptive());
        assert!(!Endpoint {
            product_id: Some(0x200e),
            ..endpoint
        }
        .supports_adaptive());
    }

    #[test]
    fn handshake_subscription_and_conversation_lifecycle() {
        let stop = Arc::new(AtomicBool::new(false));
        let s = Mutex::new(Snapshot {
            duck_enabled: true,
            ..Snapshot::default()
        });
        let mut update = Command::from_ui(1, 1).unwrap().packet().to_vec();
        update.extend_from_slice(&[4, 0, 4, 0, 0x4b, 0, 2, 0, 1, 1]);
        let mut fake = Fake {
            reads: VecDeque::from([vec![1, 0], vec![4, 0], update]),
            stop_on_empty: Some(Arc::clone(&stop)),
            ..Fake::default()
        };
        let (_tx, rx) = mpsc::sync_channel(8);
        let (ready, received) = mpsc::channel();
        run(&mut fake, &s, &stop, rx, &ready).unwrap();
        received.recv().unwrap().unwrap();
        assert_eq!(
            fake.writes,
            [
                protocol::HANDSHAKE.to_vec(),
                protocol::NOTIFICATIONS.to_vec(),
                protocol::FEATURES.to_vec()
            ]
        );
        assert_eq!(s.lock().values.conversation_awareness, Some(true));
        assert_eq!(s.lock().values.speaking, Some(true));
        assert!(fake.duck_calls.contains(&true));
        assert_eq!(fake.duck_calls.last(), Some(&false));
    }

    #[test]
    fn disconnected_handshake_never_subscribes_or_claims_connected() {
        let mut fake = Fake {
            reads: VecDeque::from([vec![]]),
            ..Fake::default()
        };
        let s = Mutex::new(Snapshot::default());
        let (_tx, rx) = mpsc::sync_channel(8);
        let (ready, _received) = mpsc::channel();
        assert!(run(&mut fake, &s, &AtomicBool::new(false), rx, &ready).is_err());
        assert_eq!(fake.writes, [protocol::HANDSHAKE]);
        assert_ne!(s.lock().phase, "connected");
    }

    #[test]
    fn silence_after_write_times_out_without_optimistic_state_change() {
        let s = connected();
        let mut fake = Fake::default();
        let error = apply_command(
            &mut fake,
            &s,
            &AtomicBool::new(false),
            &mut Decoder::default(),
            Command::from_ui(0, 3).unwrap(),
        )
        .unwrap_err();
        assert!(error.contains("未回传确认"));
        assert_eq!(s.lock().values.listening_mode, Some(2));
    }
    #[test]
    fn already_cancelled_handshake_never_opens_a_protocol_session() {
        let mut fake = Fake::default();
        let (_, rx) = mpsc::sync_channel(1);
        let (ready, _) = mpsc::channel();
        assert!(run(&mut fake, &connected(), &AtomicBool::new(true), rx, &ready).is_err());
        assert!(fake.writes.is_empty());
    }
    #[test]
    fn cancelled_subscription_does_not_continue_or_signal_ready() {
        for count in [2, 3] {
            let stop = Arc::new(AtomicBool::new(false));
            let mut fake = Fake {
                reads: VecDeque::from([protocol::HANDSHAKE_ACK.to_vec()]),
                stop_after_write: Some((count, stop.clone())),
                ..Fake::default()
            };
            let (_, rx) = mpsc::sync_channel(1);
            let (ready, received) = mpsc::channel();
            let state = Mutex::new(Snapshot::default());
            assert!(run(&mut fake, &state, &stop, rx, &ready).is_err());
            assert_eq!(fake.writes.len(), count);
            assert!(received.try_recv().is_err());
            assert_ne!(state.lock().phase, "connected");
        }
    }
    #[test]
    fn failure_clears_device_capabilities_and_local_ducking() {
        let mut s = connected().into_inner();
        s.adaptive_supported = true;
        s.duck_enabled = true;
        s.volume_message = Some("old".into());
        s.fail("lost");
        assert_eq!(s.phase, "error");
        assert_eq!(s.message, "lost");
        assert_eq!(s.values, Values::default());
        assert!(!s.duck_enabled);
        assert!(!s.adaptive_supported);
        assert_eq!(s.volume_message, None);
    }
    #[test]
    fn disconnect_can_signal_an_unacknowledged_operation() {
        let (commands, receive) = mpsc::sync_channel::<Request>(1);
        let (started, pending) = mpsc::channel();
        let stop = Arc::new(AtomicBool::new(false));
        let worker_stop = stop.clone();
        let thread = std::thread::spawn(move || {
            let _request = receive.recv().unwrap();
            started.send(()).unwrap();
            while !worker_stop.load(Ordering::Acquire) {
                std::thread::park_timeout(Duration::from_millis(1));
            }
        });
        let hub = Arc::new(ControlHub {
            session: Mutex::new(Some(Session {
                commands,
                stop,
                thread,
            })),
            state: Arc::new(connected()),
        });
        let caller = hub.clone();
        let task = std::thread::spawn(move || caller.set(0, 3));
        pending.recv_timeout(Duration::from_secs(2)).unwrap();
        let free = hub
            .session
            .try_lock_for(Duration::from_millis(500))
            .is_some();
        hub.disconnect();
        assert!(free);
        assert!(task.join().unwrap().unwrap_err().contains("中断"));
    }
    #[test]
    fn stale_queued_operation_is_discarded_without_writing() {
        let stop = Arc::new(AtomicBool::new(false));
        let mut fake = Fake {
            reads: VecDeque::from([protocol::HANDSHAKE_ACK.to_vec()]),
            stop_on_empty: Some(stop.clone()),
            ..Fake::default()
        };
        let (tx, rx) = mpsc::sync_channel(1);
        let (ready, _) = mpsc::channel();
        let (reply, result) = mpsc::channel();
        tx.send(Request {
            expected: None,
            expires: Instant::now(),
            command: Command::from_ui(0, 3).unwrap(),
            reply,
        })
        .unwrap();
        run(&mut fake, &connected(), &stop, rx, &ready).unwrap();
        assert_eq!(fake.writes.len(), 3);
        assert!(result.recv().unwrap().unwrap_err().contains("排队超时"));
    }
    #[test]
    fn cancellation_during_device_read_does_not_lower_the_volume() {
        let stop = Arc::new(AtomicBool::new(false));
        let mut fake = Fake {
            stop_on_empty: Some(stop.clone()),
            ..Fake::default()
        };
        let s = connected();
        s.lock().duck_enabled = true;
        s.lock().values.speaking = Some(true);
        s.lock().values.conversation_awareness = Some(true);
        read_updates(&mut fake, &s, &mut Decoder::default(), &stop).unwrap();
        assert!(fake.duck_calls.is_empty());
    }
    #[test]
    fn real_setting_changes_advance_revision_even_if_reverted_in_one_read() {
        let s = connected();
        let mut d = Decoder::default();
        let prev = s.lock().revision;
        let anc = Command::from_ui(0, 2).unwrap().packet();
        apply_data(&s, &mut d, &anc);
        apply_data(&s, &mut d, &[4, 0, 4, 0, 0x4b, 0, 2, 0, 1, 1]);
        assert_eq!(s.lock().revision, prev);
        let mut both = Command::from_ui(0, 3).unwrap().packet().to_vec();
        both.extend_from_slice(&anc);
        apply_data(&s, &mut d, &both);
        assert_ne!(s.lock().revision, prev);
        assert_eq!(s.lock().values.listening_mode, Some(2));
    }
    #[test]
    fn stale_setting_revision_never_writes_to_a_new_session() {
        let stop = Arc::new(AtomicBool::new(false));
        let mut fake = Fake {
            reads: VecDeque::from([protocol::HANDSHAKE_ACK.to_vec()]),
            stop_on_empty: Some(stop.clone()),
            ..Fake::default()
        };
        let (tx, rx) = mpsc::sync_channel(1);
        let (ready, _) = mpsc::channel();
        let (reply, result) = mpsc::channel();
        tx.send(Request {
            expected: Some(42),
            expires: Instant::now() + QUEUE_BUDGET,
            command: Command::from_ui(0, 3).unwrap(),
            reply,
        })
        .unwrap();
        run(&mut fake, &connected(), &stop, rx, &ready).unwrap();
        assert_eq!(fake.writes.len(), 3);
        assert!(result.recv().unwrap().unwrap_err().contains("已变化"));
    }
    #[test]
    fn system_ducking_needs_fresh_confirmed_awareness() {
        let hub = ControlHub {
            session: Mutex::new(None),
            state: Arc::new(connected()),
        };
        hub.state.lock().revision = 100;
        assert!(hub.enable_duck(100).is_err());
        hub.state.lock().values.conversation_awareness = Some(true);
        assert!(hub.enable_duck(99).is_err());
        assert!(!hub.snapshot().duck_enabled);
        hub.enable_duck(100).unwrap();
        assert!(hub.snapshot().duck_enabled);
    }
}
