//! Windows BLE advertisement watcher built on `Windows.Devices.Bluetooth.Advertisement`.
//!
//! Ported from `Source/Core/Bluetooth_win.cpp`.

use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::Arc;

use parking_lot::Mutex;
use windows::Devices::Bluetooth::Advertisement::{
    BluetoothLEAdvertisementReceivedEventArgs, BluetoothLEAdvertisementWatcher,
    BluetoothLEAdvertisementWatcherStatus, BluetoothLEAdvertisementWatcherStoppedEventArgs,
};
use windows::Foundation::{EventRegistrationToken, TypedEventHandler};
use windows::Storage::Streams::{DataReader, IBuffer};

use crate::ble::report::{self, AppleReport};

use crate::ble::{ManufacturerData, ReceivedAdvertisement};

/// Callback for each advertisement that carries Apple manufacturer data.
pub type OnReceived = Arc<dyn Fn(ReceivedAdvertisement) + Send + Sync>;
/// Callback when the watcher starts or stops.
pub type OnState = Arc<dyn Fn(WatcherState, Option<String>) + Send + Sync>;
pub(crate) type OnStatus = Arc<dyn Fn(WatcherState, i32) + Send + Sync>;

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum WatcherState {
    Started,
    Stopped,
}

#[derive(Debug)]
pub struct WatcherError(pub String);

impl std::fmt::Display for WatcherError {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        write!(f, "BLE watcher error: {}", self.0)
    }
}

impl std::error::Error for WatcherError {}

/// Event args passed to callbacks (owned copies).
#[derive(Debug, Clone)]
pub struct AdvertisementData {
    pub address: u64,
    pub rssi: i16,
    pub timestamp: i64,
    pub manufacturer_data: Vec<ManufacturerData>,
}

pub(crate) type OnReport = Arc<dyn Fn(AppleReport, u64, i16) + Send + Sync>;

#[derive(Clone)]
enum Receiver {
    Full(OnReceived),
    Report(OnReport),
}

struct Callbacks {
    on_received: Option<Receiver>,
    on_state: Option<OnStatus>,
}

/// Owns a `BluetoothLEAdvertisementWatcher` and dispatches events.
pub struct BleWatcher {
    watcher: BluetoothLEAdvertisementWatcher,
    received_token: Mutex<Option<EventRegistrationToken>>,
    stopped_token: Mutex<Option<EventRegistrationToken>>,
    callbacks: Arc<Mutex<Callbacks>>,
    running: Arc<AtomicBool>,
}

impl BleWatcher {
    pub fn new() -> windows::core::Result<Self> {
        let watcher = BluetoothLEAdvertisementWatcher::new()?;
        Ok(BleWatcher {
            watcher,
            received_token: Mutex::new(None),
            stopped_token: Mutex::new(None),
            callbacks: Arc::new(Mutex::new(Callbacks {
                on_received: None,
                on_state: None,
            })),
            running: Arc::new(AtomicBool::new(false)),
        })
    }

    pub fn set_on_received(&self, cb: OnReceived) {
        self.callbacks.lock().on_received = Some(Receiver::Full(cb));
    }

    pub(crate) fn set_on_report(&self, cb: OnReport) {
        self.callbacks.lock().on_received = Some(Receiver::Report(cb));
    }

    pub fn set_on_state(&self, cb: OnState) {
        self.set_on_status(Arc::new(move |state, code| {
            cb(
                state,
                (code != 0).then(|| format!("BluetoothError({code})")),
            );
        }));
    }

    pub(crate) fn set_on_status(&self, cb: OnStatus) {
        self.callbacks.lock().on_state = Some(cb);
    }

    pub fn start(&self) -> Result<(), WatcherError> {
        if self.running.load(Ordering::SeqCst) {
            return Ok(());
        }

        let callbacks = self.callbacks.clone();
        let active = self.running.clone();
        let received_handler = TypedEventHandler::<
            BluetoothLEAdvertisementWatcher,
            BluetoothLEAdvertisementReceivedEventArgs,
        >::new(move |_sender, args| {
            if !active.load(Ordering::SeqCst) {
                return Ok(());
            }
            if let Some(args) = args.as_ref() {
                // Expired WinRT objects are ignored just like missing records.
                let _ = dispatch_advertisement(args, &callbacks);
            }
            Ok(())
        });

        let callbacks = self.callbacks.clone();
        let running = self.running.clone();
        let stopped_handler = TypedEventHandler::<
            BluetoothLEAdvertisementWatcher,
            BluetoothLEAdvertisementWatcherStoppedEventArgs,
        >::new(move |sender, args| {
            // A requested stop already notified the caller before this async event.
            if !running.swap(false, Ordering::SeqCst) {
                return Ok(());
            }
            let mut error = args
                .as_ref()
                .and_then(|event| event.Error().ok())
                .map_or(0, |reason| reason.0);
            if error == 0
                && sender.as_ref().and_then(|watcher| watcher.Status().ok())
                    == Some(BluetoothLEAdvertisementWatcherStatus::Aborted)
            {
                error = -3;
            }
            let callback = callbacks.lock().on_state.clone();
            if let Some(cb) = callback {
                cb(WatcherState::Stopped, error);
            }
            Ok(())
        });

        let rt = self
            .watcher
            .Received(&received_handler)
            .map_err(|e| WatcherError(e.to_string()))?;
        *self.received_token.lock() = Some(rt);

        let st = self
            .watcher
            .Stopped(&stopped_handler)
            .map_err(|e| WatcherError(e.to_string()))?;
        *self.stopped_token.lock() = Some(st);

        // A disabled adapter can abort while Start is still returning.
        self.running.store(true, Ordering::SeqCst);
        if let Err(error) = self.watcher.Start() {
            self.running.store(false, Ordering::SeqCst);
            return Err(WatcherError(error.to_string()));
        }
        if !self.is_running() {
            return Err(WatcherError("Scanner aborted during startup".into()));
        }

        let callback = self.callbacks.lock().on_state.clone();
        if let Some(cb) = callback {
            cb(WatcherState::Started, 0);
        }
        Ok(())
    }

    pub fn stop(&self) -> Result<(), WatcherError> {
        // The FFI drops this watcher immediately. Do not rely on an OS callback
        // whose registration will be removed in Drop.
        if !self.running.swap(false, Ordering::SeqCst) {
            return Ok(());
        }
        let result = self.watcher.Stop().map_err(|e| WatcherError(e.to_string()));
        let callback = self.callbacks.lock().on_state.clone();
        if let Some(cb) = callback {
            cb(WatcherState::Stopped, if result.is_err() { -4 } else { 0 });
        }
        result
    }

    pub fn is_running(&self) -> bool {
        self.running.load(Ordering::SeqCst)
    }
}

impl Drop for BleWatcher {
    fn drop(&mut self) {
        let _ = self.stop();
        if let Some(token) = self.received_token.lock().take() {
            let _ = self.watcher.RemoveReceived(token);
        }
        if let Some(token) = self.stopped_token.lock().take() {
            let _ = self.watcher.RemoveStopped(token);
        }
    }
}

fn read_bytes(buffer: IBuffer, out: &mut [u8]) -> bool {
    out.is_empty()
        || DataReader::FromBuffer(&buffer)
            .and_then(|reader| reader.ReadBytes(out))
            .is_ok()
}

fn dispatch_advertisement(
    args: &BluetoothLEAdvertisementReceivedEventArgs,
    callbacks: &Mutex<Callbacks>,
) -> windows::core::Result<()> {
    let manufacturers = args.Advertisement()?.ManufacturerData()?;
    let mut records = (0..manufacturers.Size()?)
        .filter_map(|i| {
            let record = manufacturers.GetAt(i).ok()?;
            if record.CompanyId().ok()? != crate::protocol::VENDOR_ID {
                return None;
            }
            let buffer = record.Data().ok()?;
            Some((buffer.Length().unwrap_or(0) as usize, buffer))
        })
        .peekable();
    if records.peek().is_none() {
        return Ok(());
    }

    // Never hold this lock while calling the consumer.
    let receiver = callbacks.lock().on_received.clone();
    match receiver {
        Some(Receiver::Report(callback)) => {
            if let Some(report) = report::decode(records, read_bytes) {
                callback(
                    report,
                    args.BluetoothAddress()?,
                    args.RawSignalStrengthInDBm()?,
                );
            }
        }
        Some(Receiver::Full(callback)) => {
            // The public Rust API still supplies every owned Apple payload.
            let manufacturer_data: Vec<_> = records
                .filter_map(|(len, buffer)| {
                    let mut data = vec![0; len];
                    read_bytes(buffer, &mut data).then_some(ManufacturerData {
                        company_id: crate::protocol::VENDOR_ID,
                        data,
                    })
                })
                .collect();
            if !manufacturer_data.is_empty() {
                callback(ReceivedAdvertisement {
                    address: args.BluetoothAddress()?,
                    rssi: args.RawSignalStrengthInDBm()?,
                    timestamp: args.Timestamp()?.UniversalTime,
                    manufacturer_data,
                });
            }
        }
        None => {}
    }
    Ok(())
}
