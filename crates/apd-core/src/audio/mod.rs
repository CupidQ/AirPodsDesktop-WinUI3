//! User-initiated system output control. Neither the observation nor the
//! endpoint identifier is written to disk. No input device is opened.
use serde::{Deserialize, Serialize};
use std::ffi::{c_char, CStr};

#[cfg(windows)]
pub(crate) mod windows;

#[derive(Debug, Deserialize, PartialEq, Serialize)]
#[serde(deny_unknown_fields)]
struct Stamp {
    id: String,
    session: Option<String>,
    scalar: f32,
    muted: bool,
}

#[derive(Serialize)]
struct Snapshot {
    stamp: Stamp,
    name: String,
    channels: Option<u32>,
    steps: Option<u32>,
}

#[derive(Serialize)]
struct SessionInfo {
    device: Snapshot,
    label: String,
    active: bool,
    system: bool,
    process_id: u32,
}

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Request {
    role: u8,
    #[serde(default)]
    application: bool,
    expected: Option<Stamp>,
    master: Option<Stamp>,
    level: Option<u8>,
    mute: Option<bool>,
}

#[derive(Debug, PartialEq)]
enum Edit {
    Read,
    Level(f32),
    Mute(bool),
}

impl Request {
    fn validate(&self) -> Result<Edit, String> {
        let session = self
            .expected
            .as_ref()
            .and_then(|stamp| stamp.session.as_deref());
        if self.application != session.is_some() || session.is_some_and(str::is_empty) {
            return Err("应用音频会话无效，请刷新后再选择。".into());
        }
        if self.expected.as_ref().is_some_and(|s| {
            s.id.trim().is_empty()
                || !(0.0..=1.0).contains(&s.scalar)
                || s.session.as_deref().is_some_and(|id| id.trim().is_empty())
        }) {
            return Err("上次读取的输出状态无效，请重新读取。".into());
        }
        if let Some(master) = self.master.as_ref() {
            if !self.application
                || master.session.is_some()
                || !(0.0..=1.0).contains(&master.scalar)
                || self
                    .expected
                    .as_ref()
                    .is_none_or(|app| master.id.is_empty() || master.id != app.id)
            {
                return Err("应用和系统输出不匹配，请刷新后再试。".into());
            }
        }
        match (&self.expected, self.level, self.mute) {
            (None, None, None) => Ok(Edit::Read),
            (Some(_), Some(level @ 0..=100), None) => Ok(Edit::Level(f32::from(level) / 100.0)),
            (Some(_), None, Some(value)) => Ok(Edit::Mute(value)),
            _ => Err("请先读取输出设备，每次只能调整一项。".into()),
        }
    }

    fn check_master(&self, current: Option<&Stamp>) -> Result<(), String> {
        let Some(expected) = &self.master else {
            if let Some(app) = &self.expected {
                let raises = self
                    .level
                    .is_some_and(|level| f32::from(level) / 100.0 > app.scalar);
                if self.application && (raises || self.mute == Some(false)) {
                    return Err("无法核对系统总音量，请刷新后再调高或取消静音。".into());
                }
            }
            return Ok(());
        };
        let Some(current) = current else {
            return Err("无法确认系统音量，请刷新应用列表。".into());
        };
        if expected.id != current.id
            || current.session.is_some()
            || expected.muted != current.muted
            || !(0.0..=1.0).contains(&current.scalar)
            || (expected.scalar - current.scalar).abs() > 0.0001
        {
            return Err("系统总音量或静音状态已改变，请刷新后再核对。".into());
        }
        Ok(())
    }

    fn check(&self, current: &Stamp) -> Result<Edit, String> {
        let edit = self.validate()?;
        if let Some(expected) = self.expected.as_ref() {
            if expected.id.is_empty() || expected.id != current.id {
                return Err("Windows 已切换输出设备。请刷新后再调整。".into());
            }
            if expected.session != current.session {
                return Err("音频会话已更换，请刷新后再选择。".into());
            }
            if expected.muted != current.muted
                || !(0.0..=1.0).contains(&current.scalar)
                || (expected.scalar - current.scalar).abs() > 0.0001
            {
                return Err("音量或静音状态已在别处改变，请刷新后再试。".into());
            }
        }
        Ok(edit)
    }
}

fn run(input: &[u8]) -> Result<Snapshot, String> {
    let command: Request = serde_json::from_slice(input).map_err(|_| "无效的音量请求")?;
    if command.role > 1 {
        return Err("未知音频角色".into());
    }
    command.validate()?;
    #[cfg(not(windows))]
    let _ = (Request::check, Request::check_master);
    #[cfg(windows)]
    return windows::output(command);
    #[cfg(not(windows))]
    Err("需要 Windows 音频服务".into())
}

fn list(role: u8) -> Result<Vec<SessionInfo>, String> {
    if role > 1 {
        return Err("未知音频角色".into());
    }
    #[cfg(windows)]
    return windows::mixer::sessions(role);
    #[cfg(not(windows))]
    Err("需要 Windows 音频服务".into())
}

/// Return output sessions as JSON. The caller frees the reply with apd_string_free.
#[no_mangle]
pub extern "C" fn apd_output_sessions(role: u8) -> *mut c_char {
    let result = std::panic::catch_unwind(|| list(role))
        .unwrap_or_else(|_| Err("读取应用音频会话失败".into()));
    crate::ffi::json_string(match result {
        Ok(sessions) => serde_json::json!({"sessions":sessions, "error":null}),
        Err(error) => serde_json::json!({"sessions":[], "error":error}),
    })
}

/// Returns a JSON reply. Release it exactly once with apd_string_free.
/// # Safety
/// The request must be null or a readable NUL-terminated UTF-8 string.
#[no_mangle]
pub unsafe extern "C" fn apd_output(request: *const c_char) -> *mut c_char {
    let result = std::panic::catch_unwind(|| {
        if request.is_null() {
            return Err("音量请求为空".into());
        }
        run(CStr::from_ptr(request).to_bytes())
    })
    .unwrap_or_else(|_| Err("无法访问音频输出".into()));
    let response = match result {
        Ok(output) => serde_json::json!({"device":output, "error":null}),
        Err(error) => serde_json::json!({"device":null, "error":error}),
    };
    crate::ffi::json_string(response)
}

#[cfg(test)]
mod tests {
    #[test]
    fn invalid_role_and_malformed_commands_never_open_windows_audio() {
        assert!(super::run(br#"{"role":2}"#).is_err());
        assert!(super::run(br#"{"role":0,"unexpected":true}"#).is_err());
        assert!(super::run(&[]).is_err());
    }

    use super::{Edit, Request, Stamp};

    fn device(id: &str, scalar: f32, muted: bool) -> Stamp {
        Stamp {
            id: id.into(),
            session: None,
            scalar,
            muted,
        }
    }

    #[test]
    fn never_edit_a_different_output_or_override_an_external_change() {
        let command = Request {
            role: 0,
            application: false,
            master: None,
            expected: Some(device("headset", 0.35, false)),
            level: Some(20),
            mute: None,
        };
        assert!(command.check(&device("speakers", 0.35, false)).is_err());
        assert!(command.check(&device("headset", 0.60, false)).is_err());
        assert!(command.check(&device("headset", 0.35, true)).is_err());
        assert_eq!(
            command.check(&device("headset", 0.35, false)),
            Ok(Edit::Level(0.2))
        );
    }

    #[test]
    fn reject_out_of_range_unobserved_and_ambiguous_writes() {
        let mut request = Request {
            role: 0,
            application: false,
            master: None,
            expected: None,
            level: Some(30),
            mute: None,
        };
        assert!(request.validate().is_err());
        request.expected = Some(device("test", 0.2, true));
        request.level = Some(101);
        assert!(request.validate().is_err());
        request.level = Some(0);
        request.mute = Some(true);
        assert!(request.validate().is_err());
        request.level = None;
        assert_eq!(request.validate(), Ok(Edit::Mute(true)));
    }

    #[test]
    fn never_fall_back_to_master_when_an_app_session_disappears() {
        let mut expected = device("endpoint", 0.7, false);
        expected.session = Some("original".into());
        let mut request = Request {
            role: 0,
            application: true,
            master: None,
            expected: Some(expected),
            level: None,
            mute: Some(true),
        };
        let mut actual = device("endpoint", 0.7, false);
        assert!(request.check(&actual).is_err());
        actual.session = Some("replacement".into());
        assert!(request.check(&actual).is_err());
        actual.session = Some("original".into());
        assert_eq!(request.check(&actual), Ok(Edit::Mute(true)));
        request.application = false;
        assert!(request.validate().is_err());
        request.application = true;
        request.expected = None;
        assert!(request.validate().is_err());
    }

    #[test]
    fn mixer_requires_the_same_master_snapshot_before_raising_volume() {
        let mut app = device("earphones", 0.25, false);
        app.session = Some("instance".into());
        let mut request = Request {
            role: 0,
            application: true,
            expected: Some(app),
            master: None,
            level: Some(40),
            mute: None,
        };
        assert!(request.check_master(None).is_err());
        request.level = Some(12);
        assert!(request.check_master(None).is_ok());
        request.level = None;
        request.mute = Some(false);
        assert!(request.check_master(None).is_err());
        request.master = Some(device("earphones", 0.35, false));
        assert!(request
            .check_master(Some(&device("earphones", 0.35, false)))
            .is_ok());
        for changed in [
            device("earphones", 0.35, true),
            device("earphones", 0.9, false),
            device("speakers", 0.35, false),
            device("earphones", f32::NAN, false),
        ] {
            assert!(request.check_master(Some(&changed)).is_err());
        }
    }

    #[test]
    fn invalid_observations_never_pass_as_legal_commands() {
        for bad in [
            device("", 0.4, false),
            device(" ", 0.4, false),
            device("id", -0.00001, true),
            device("id", 1.00001, false),
            device("id", f32::NAN, false),
        ] {
            let request = Request {
                role: 0,
                application: false,
                master: None,
                expected: Some(bad),
                level: Some(0),
                mute: None,
            };
            assert!(request.validate().is_err());
        }
    }
}
