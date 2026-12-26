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

use crate::ble::{ManufacturerData, ReceivedAdvertisement};

/// Callback for each advertisement that carries Apple manufacturer data.
pub type OnReceived = Arc<dyn Fn(ReceivedAdvertisement) + Send + Sync>;
/// Callback when the watcher starts or stops.
pub type OnState = Arc<dyn Fn(WatcherState, Option<String>) + Send + Sync>;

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

struct Callbacks {
    on_received: Option<OnReceived>,
    on_state: Option<OnState>,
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
        self.callbacks.lock().on_received = Some(cb);
    }

    pub fn set_on_state(&self, cb: OnState) {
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
                if let Some(data) = extract_advertisement(args) {
                    if !data.manufacturer_data.is_empty() {
                        let callback = callbacks.lock().on_received.clone();
                        if let Some(cb) = callback {
                            cb(data);
                        }
                    }
                }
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
            let mut error: Option<String> = None;
            if let Some(args) = args.as_ref() {
                if let Ok(err) = args.Error() {
                    // 0 = Success
                    if err.0 != 0 {
                        error = Some(format!("BluetoothError({})", err.0));
                    }
                }
            }
            if error.is_none() {
                if let Some(sender) = sender.as_ref() {
                    if let Ok(status) = sender.Status() {
                        if status == BluetoothLEAdvertisementWatcherStatus::Aborted {
                            error = Some("Aborted".into());
                        }
                    }
                }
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
            cb(WatcherState::Started, None);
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
            cb(
                WatcherState::Stopped,
                result.as_ref().err().map(ToString::to_string),
            );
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

fn extract_advertisement(
    args: &BluetoothLEAdvertisementReceivedEventArgs,
) -> Option<ReceivedAdvertisement> {
    let address = args.BluetoothAddress().ok()?;
    let rssi = args.RawSignalStrengthInDBm().ok()?;
    // DateTime::UniversalTime is in 100-ns ticks since 1601-01-01.
    let timestamp = args.Timestamp().ok()?.UniversalTime;

    let advertisement = args.Advertisement().ok()?;
    let mfrs = advertisement.ManufacturerData().ok()?;

    let mut manufacturer_data = Vec::new();
    for i in 0..mfrs.Size().unwrap_or(0) {
        if let Ok(mfr) = mfrs.GetAt(i) {
            let company_id = match mfr.CompanyId() {
                Ok(id) if id == crate::protocol::VENDOR_ID => id,
                _ => continue,
            };
            let data_buf = match mfr.Data().ok() {
                Some(d) => d,
                None => continue,
            };
            let len = data_buf.Length().unwrap_or(0) as usize;
            let mut bytes = vec![0u8; len];
            if len > 0 {
                use windows::Storage::Streams::DataReader;
                let reader = match DataReader::FromBuffer(&data_buf) {
                    Ok(reader) => reader,
                    Err(_) => continue,
                };
                if reader.ReadBytes(&mut bytes).is_err() {
                    continue;
                }
            }
            manufacturer_data.push(ManufacturerData {
                company_id,
                data: bytes,
            });
        }
    }

    Some(ReceivedAdvertisement {
        address,
        rssi,
        timestamp,
        manufacturer_data,
    })
}
