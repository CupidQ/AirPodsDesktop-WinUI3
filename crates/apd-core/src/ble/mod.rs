//! Bluetooth Low Energy advertisement scanning.

#[cfg(any(windows, test))]
pub(crate) mod report;

#[cfg(any(windows, test))]
pub(crate) mod session;

#[cfg(windows)]
pub mod watcher;

#[cfg(windows)]
pub use watcher::{AdvertisementData, BleWatcher, WatcherError, WatcherState};

/// Manufacturer-data entry extracted from an advertisement.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct ManufacturerData {
    pub company_id: u16,
    pub data: Vec<u8>,
}

/// Normalized advertisement received from the OS.
#[derive(Debug, Clone)]
pub struct ReceivedAdvertisement {
    pub address: u64,
    pub rssi: i16,
    /// Monotonic timestamp from the OS (100 ns units on Windows).
    pub timestamp: i64,
    pub manufacturer_data: Vec<ManufacturerData>,
}

impl ReceivedAdvertisement {
    /// Return Apple manufacturer payload if present.
    pub fn apple_payload(&self) -> Option<&[u8]> {
        self.manufacturer_data
            .iter()
            .find(|m| m.company_id == crate::protocol::VENDOR_ID)
            .map(|m| m.data.as_slice())
    }

    /// Multiple Apple records can coexist. Ignore unrelated Continuity payloads.
    pub fn airpods_packet(&self) -> Option<crate::protocol::AirPodsPacket> {
        self.manufacturer_data
            .iter()
            .filter(|m| m.company_id == crate::protocol::VENDOR_ID)
            .find_map(|m| crate::protocol::AirPodsPacket::parse(&m.data))
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn finds_first_valid_apple_record_only() {
        let mut data = vec![0; crate::protocol::PACKET_LEN];
        data[..2].copy_from_slice(&[7, 25]);
        let mut adv = ReceivedAdvertisement {
            address: 1,
            rssi: -50,
            timestamp: 0,
            manufacturer_data: vec![
                ManufacturerData {
                    company_id: 1,
                    data: data.clone(),
                },
                ManufacturerData {
                    company_id: crate::protocol::VENDOR_ID,
                    data: vec![0x10],
                },
            ],
        };
        assert!(adv.airpods_packet().is_none());
        adv.manufacturer_data.push(ManufacturerData {
            company_id: crate::protocol::VENDOR_ID,
            data,
        });
        assert!(adv.airpods_packet().is_some());
    }
}
