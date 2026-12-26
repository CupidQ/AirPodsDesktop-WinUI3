//! Re-enumerate on demand. Never keep apartment-bound interfaces between calls.
use super::{default_endpoint, endpoint_id, friendly_name, take_string, Apartment, CLSCTX_ALL};
use crate::audio::{SessionInfo, Snapshot, Stamp};
use windows::core::Interface;
use windows::Win32::Media::Audio::{
    AudioSessionStateActive, AudioSessionStateExpired, IAudioSessionControl2,
    IAudioSessionManager2, IMMDevice, ISimpleAudioVolume,
};

struct Session {
    id: String,
    control: IAudioSessionControl2,
    volume: ISimpleAudioVolume,
}

impl Session {
    fn read(&self, output: &str, name: &str) -> Option<Snapshot> {
        let scalar = unsafe { self.volume.GetMasterVolume() }.ok()?;
        if !(0.0..=1.0).contains(&scalar) {
            return None;
        }
        let muted = unsafe { self.volume.GetMute() }.ok()?.as_bool();
        Some(Snapshot {
            stamp: Stamp {
                id: output.into(),
                session: Some(self.id.clone()),
                scalar,
                muted,
            },
            name: name.into(),
            channels: None,
            steps: None,
        })
    }
}

fn enumerate(endpoint: &IMMDevice) -> Result<Vec<Session>, String> {
    let manager: IAudioSessionManager2 =
        unsafe { endpoint.Activate(CLSCTX_ALL, None) }.map_err(|_| "无法打开此输出的混音器")?;
    let sessions = unsafe { manager.GetSessionEnumerator() }.map_err(|_| "无法读取音频会话")?;
    let count = unsafe { sessions.GetCount() }.map_err(|_| "无法读取会话数量")?;
    Ok((0..count)
        .filter_map(|i| unsafe {
            let item = sessions.GetSession(i).ok()?;
            if item.GetState().ok()? == AudioSessionStateExpired {
                return None;
            }
            let control = item.cast::<IAudioSessionControl2>().ok()?;
            let id = take_string(control.GetSessionInstanceIdentifier().ok()?)?;
            if id.is_empty() {
                return None;
            }
            Some(Session {
                id,
                control,
                volume: item.cast().ok()?,
            })
        })
        .collect())
}

pub(in crate::audio) fn sessions(role: u8) -> Result<Vec<SessionInfo>, String> {
    let _apartment = Apartment::open()?;
    let endpoint = default_endpoint(role)?;
    let id = endpoint_id(&endpoint)?;
    let name = friendly_name(&endpoint);
    Ok(enumerate(&endpoint)?
        .into_iter()
        .filter_map(|session| unsafe {
            let state = session.control.GetState().ok()?;
            if state == AudioSessionStateExpired {
                return None;
            }
            let label = session
                .control
                .GetDisplayName()
                .ok()
                .and_then(take_string)
                .unwrap_or_default();
            Some(SessionInfo {
                device: session.read(&id, &name)?,
                label,
                active: state == AudioSessionStateActive,
                system: session.control.IsSystemSoundsSession().0 == 0,
                process_id: session.control.GetProcessId().unwrap_or_default(),
            })
        })
        .collect())
}
