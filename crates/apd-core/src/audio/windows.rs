pub(in crate::audio) mod mixer;
use super::{Edit, Request, Snapshot, Stamp};
use windows::Win32::Devices::FunctionDiscovery::PKEY_Device_FriendlyName;
use windows::Win32::Media::Audio::Endpoints::IAudioEndpointVolume;
use windows::Win32::Media::Audio::{
    eCommunications, eMultimedia, eRender, IMMDevice, IMMDeviceEnumerator, MMDeviceEnumerator,
};
use windows::Win32::System::Com::{
    CoCreateInstance, CoInitializeEx, CoTaskMemFree, CoUninitialize, CLSCTX_ALL,
    COINIT_MULTITHREADED, STGM_READ,
};

pub(crate) struct Apartment;

impl Apartment {
    pub(crate) fn open() -> Result<Self, String> {
        unsafe {
            CoInitializeEx(None, COINIT_MULTITHREADED)
                .ok()
                .map_err(|_| "无法初始化音频服务")?;
        }
        Ok(Self)
    }
}

impl Drop for Apartment {
    fn drop(&mut self) {
        unsafe {
            CoUninitialize();
        }
    }
}

pub(crate) fn default_endpoint(role: u8) -> Result<IMMDevice, String> {
    unsafe {
        let enumerator: IMMDeviceEnumerator =
            CoCreateInstance(&MMDeviceEnumerator, None, CLSCTX_ALL)
                .map_err(|_| "无法访问 Windows 音频服务")?;
        let role = if role == 1 {
            eCommunications
        } else {
            eMultimedia
        };
        enumerator
            .GetDefaultAudioEndpoint(eRender, role)
            .map_err(|_| "没有默认音频输出，请连接耳机或扬声器。".into())
    }
}

pub(crate) fn volume(endpoint: &IMMDevice) -> Result<IAudioEndpointVolume, String> {
    unsafe { endpoint.Activate(CLSCTX_ALL, None) }
        .map_err(|_| "输出设备不支持系统音量控制。".into())
}

// GetId, GetDisplayName and GetSessionInstanceIdentifier return a buffer
// allocated with CoTaskMemAlloc, including on string conversion failure.
fn take_string(raw: windows::core::PWSTR) -> Option<String> {
    if raw.is_null() {
        return None;
    }
    unsafe {
        let value = raw.to_string().ok();
        CoTaskMemFree(Some(raw.0.cast()));
        value
    }
}

fn endpoint_id(endpoint: &IMMDevice) -> Result<String, String> {
    unsafe { endpoint.GetId() }
        .ok()
        .and_then(take_string)
        .filter(|id| !id.is_empty())
        .ok_or_else(|| "无法核对输出设备".into())
}

fn friendly_name(endpoint: &IMMDevice) -> String {
    unsafe {
        endpoint
            .OpenPropertyStore(STGM_READ)
            .and_then(|s| s.GetValue(&PKEY_Device_FriendlyName))
            .map(|value| value.to_string())
            .unwrap_or_default()
    }
}

fn stamp(id: String, volume: &IAudioEndpointVolume) -> Result<Stamp, String> {
    unsafe {
        let scalar = volume
            .GetMasterVolumeLevelScalar()
            .map_err(|_| "无法读取当前音量")?;
        let muted = volume.GetMute().map_err(|_| "无法读取静音状态")?.as_bool();
        if !(0.0..=1.0).contains(&scalar) {
            return Err("设备未报告有效的音量。".into());
        }
        Ok(Stamp {
            id,
            session: None,
            scalar,
            muted,
        })
    }
}

pub(super) fn output(command: Request) -> Result<Snapshot, String> {
    if command.application {
        return mixer::adjust(command);
    }
    let _apartment = Apartment::open()?;
    let endpoint = default_endpoint(command.role)?;
    let volume = volume(&endpoint)?;
    let id = endpoint_id(&endpoint)?;
    let name = friendly_name(&endpoint);
    let channels = unsafe { volume.GetChannelCount() }.ok();
    let (mut index, mut count) = (0, 0);
    let steps = unsafe { volume.GetVolumeStepInfo(&mut index, &mut count) }
        .ok()
        .filter(|_| count > 0)
        .map(|_| count);
    let before = stamp(id.clone(), &volume)?;
    let operation = command.check(&before)?;
    if operation != Edit::Read && endpoint_id(&default_endpoint(command.role)?)? != id {
        return Err("写入前输出已切换，请重新确认音量。".into());
    }
    unsafe {
        match operation {
            Edit::Read => {
                return Ok(Snapshot {
                    stamp: before,
                    name,
                    channels,
                    steps,
                })
            }
            Edit::Level(value) => volume.SetMasterVolumeLevelScalar(value, std::ptr::null()),
            Edit::Mute(muted) => volume.SetMute(muted, std::ptr::null()),
        }
        .map_err(|_| "Windows 未能调整音量，请检查输出设备。")?;
    }
    // Hold the exact interface during the write. If Windows changed the
    // default at the same time, never paint an old snapshot as the new device.
    if endpoint_id(&default_endpoint(command.role)?)? != id {
        return Err("调整期间输出发生变化，请刷新并核对两个设备的音量。".into());
    }
    let stamp = stamp(id, &volume)?;
    Ok(Snapshot {
        stamp,
        name,
        channels,
        steps,
    })
}
