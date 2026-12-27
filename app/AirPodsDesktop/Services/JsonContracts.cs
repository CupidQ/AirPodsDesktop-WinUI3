using System.Text.Json.Serialization;

namespace AirPodsDesktop.Services;

// Control/audio replies use serde's snake_case names. Nearby discovery and
// settings have a different wire contract and must keep their original names.
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(ControlDevices))]
[JsonSerializable(typeof(ControlResult))]
[JsonSerializable(typeof(ControlSnapshot))]
[JsonSerializable(typeof(OutputRequest))]
[JsonSerializable(typeof(OutputReply))]
[JsonSerializable(typeof(MixerReply))]
internal partial class ControlJson : JsonSerializerContext;

[JsonSerializable(typeof(SourceList))]
[JsonSerializable(typeof(SettingsPreview))]
internal partial class DeviceJson : JsonSerializerContext;

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(DesktopPreferences))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(bool))]
internal partial class PreferenceJson : JsonSerializerContext;

[JsonSourceGenerationOptions(MaxDepth = 6, WriteIndented = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(LayoutTransfer.Document))]
internal partial class LayoutJson : JsonSerializerContext;
