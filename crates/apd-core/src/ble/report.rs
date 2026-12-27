use crate::protocol::{AirPodsPacket, PACKET_LEN};

#[derive(Debug, PartialEq, Eq)]
pub(crate) enum AppleReport {
    AirPods(AirPodsPacket),
    Other,
}

/// Process one advertisement. Other Continuity services still contribute
/// one diagnostics event, but never need their payload copied into Rust.
/// Retain the first valid packet, even after unreadable or unrelated data.
pub(crate) fn decode<T>(
    records: impl IntoIterator<Item = (usize, T)>,
    mut read: impl FnMut(T, &mut [u8]) -> bool,
) -> Option<AppleReport> {
    let mut bytes = [0; PACKET_LEN];
    let mut other = false;
    for (len, data) in records {
        if len == PACKET_LEN {
            if !read(data, &mut bytes) {
                continue;
            }
            if let Some(packet) = AirPodsPacket::parse(&bytes) {
                return Some(AppleReport::AirPods(packet));
            }
        }
        other = true;
    }
    other.then_some(AppleReport::Other)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn skips_other_packet_lengths_and_stops_at_first_valid_record() {
        let mut reads = Vec::new();
        let records = [(1, 0), (usize::MAX, 1), (27, 2), (27, 3), (27, 4), (27, 5)];
        let result = decode(records, |id, data| {
            reads.push(id);
            if id == 2 {
                return false;
            }
            data.fill(0);
            if id >= 4 {
                data[..3].copy_from_slice(&[7, 25, id]);
            }
            true
        });
        assert_eq!(reads, [2, 3, 4]);
        let Some(AppleReport::AirPods(packet)) = result else {
            panic!("missing advertisement")
        };
        assert_eq!(packet.raw[2], 4);
    }

    #[test]
    fn unrelated_services_count_once_and_unreadable_buffers_are_ignored() {
        assert_eq!(
            decode([(0, ()), (24, ())], |_, _| unreachable!()),
            Some(AppleReport::Other)
        );
        assert_eq!(decode([(27, ())], |_, _| true), Some(AppleReport::Other));
        assert_eq!(decode([(27, ())], |_, _| false), None);
        assert_eq!(decode::<()>([], |_, _| unreachable!()), None);
    }

    #[test]
    fn agrees_with_the_owned_api_for_mixed_advertisements() {
        use crate::ble::{ManufacturerData, ReceivedAdvertisement};
        use crate::protocol::VENDOR_ID;
        let mut valid = [0; PACKET_LEN];
        valid[..2].copy_from_slice(&[7, 25]);
        let samples: [&[u8]; 6] = [&[], &[1; 8], &[2; 26], &[3; 27], &valid, &[7; 28]];
        for first in samples {
            for second in samples {
                for third in samples {
                    let data = [first, second, third];
                    let owned = ReceivedAdvertisement {
                        address: 1,
                        rssi: -55,
                        timestamp: 0,
                        manufacturer_data: data
                            .iter()
                            .map(|bytes| ManufacturerData {
                                company_id: VENDOR_ID,
                                data: bytes.to_vec(),
                            })
                            .collect(),
                    };
                    let report = decode(data.map(|bytes| (bytes.len(), bytes)), |bytes, out| {
                        out.copy_from_slice(bytes);
                        true
                    });
                    assert_eq!(
                        report,
                        Some(
                            owned
                                .airpods_packet()
                                .map_or(AppleReport::Other, AppleReport::AirPods)
                        )
                    );
                }
            }
        }
    }
}
