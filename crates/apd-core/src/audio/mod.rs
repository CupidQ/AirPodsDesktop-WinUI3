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
    scalar: f32,
    muted: bool,
}

#[derive(Serialize)]
struct Snapshot {
    stamp: Stamp,
    name: String,
}

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Request {
    role: u8,
}

fn run(input: &[u8]) -> Result<Snapshot, String> {
    let command: Request = serde_json::from_slice(input).map_err(|_| "无效的音量请求")?;
    if command.role > 1 {
        return Err("未知音频角色".into());
    }
    #[cfg(windows)]
    return windows::output(command);
    #[cfg(not(windows))]
    Err("需要 Windows 音频服务".into())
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
}
