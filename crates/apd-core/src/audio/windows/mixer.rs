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

pub(super) fn adjust(request: crate::audio::Request) -> Result<Snapshot, String> {
    use crate::audio::Edit;
    let _apartment = Apartment::open()?;
    let endpoint = default_endpoint(request.role)?;
    let id = endpoint_id(&endpoint)?;
    let expected = request.expected.as_ref().ok_or("未选择应用")?;
    if id != expected.id {
        return Err("系统输出已变化，请刷新应用列表。".into());
    }
    let session = enumerate(&endpoint)?
        .into_iter()
        .find(|s| Some(s.id.as_str()) == expected.session.as_deref())
        .ok_or("此应用的音频会话已结束。请刷新后再选择。")?;
    let name = friendly_name(&endpoint);
    if endpoint_id(&default_endpoint(request.role)?)? != id {
        return Err("应用列表加载期间输出已切换，请刷新。".into());
    }
    if unsafe { session.control.GetState() }.map_err(|_| "无法确认会话状态")?
        == AudioSessionStateExpired
    {
        return Err("此应用的音频会话已结束，请刷新。".into());
    }
    let master = if request.master.is_some() {
        Some(super::stamp(id.clone(), &super::volume(&endpoint)?)?)
    } else {
        None
    };
    request.check_master(master.as_ref())?;
    let before = session.read(&id, &name).ok_or("无法核对所选会话")?;
    let edit = request.check(&before.stamp)?;
    unsafe {
        match edit {
            Edit::Read => return Ok(before),
            Edit::Level(scalar) => session.volume.SetMasterVolume(scalar, std::ptr::null()),
            Edit::Mute(value) => session.volume.SetMute(value, std::ptr::null()),
        }
        .map_err(|_| "所选应用未接受音量调整")?;
    }
    if endpoint_id(&default_endpoint(request.role)?)? != id {
        return Err("调整期间系统切换了输出，请检查 Windows 音量合成器。".into());
    }
    session
        .read(&id, &name)
        .ok_or_else(|| "调整后会话已结束，请重新读取。".into())
}
