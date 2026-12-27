using System.Text.Json;
using System.Text.Json.Serialization;

namespace AirPodsDesktop.Services;

// Keep the original flat JSON layout. Only explicitly listed visual properties can
// be captured or applied. Missing fields in old layouts leave current choices alone.
internal sealed record AppearanceProfile(string Name)
{
    [JsonExtensionData, JsonInclude]
    public Dictionary<string, JsonElement> Values { get; internal set; } = [];

    public override string ToString() => Name;

    public static AppearanceProfile Capture(string name, DesktopPreferences p)
    {
        var profile = new AppearanceProfile(name);
        foreach (var option in StyleOption.All.Where(o => !o.Private))
        {
            int value = option.Read(p);
            profile.Values.Add(option.Key, option.Choices == null
                ? JsonSerializer.SerializeToElement(value != 0, PreferenceJson.Default.Boolean)
                : JsonSerializer.SerializeToElement(value, PreferenceJson.Default.Int32));
        }
        return profile;
    }

    private int? Read(StyleOption option)
    {
        if (option.Private || !Values.TryGetValue(option.Key, out var value)) return null;
        if (option.Choices is not { } choices)
            return value.ValueKind is JsonValueKind.True or JsonValueKind.False ? (value.GetBoolean() ? 1 : 0) : null;
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int index)
            && index >= 0 && index < choices.Length ? index : null;
    }

    public AppearanceProfile Validated()
    {
        var result = new AppearanceProfile(Name.Trim());
        foreach (var option in StyleOption.All)
            if (Read(option) != null) result.Values.Add(option.Key, Values[option.Key]);
        return result;
    }

    public DesktopPreferences Apply(DesktopPreferences current, bool useDevice = true, bool useBar = true,
        bool useLaunch = true, bool useWindow = true, bool? useMotion = null, bool? useMini = null)
    {
        foreach (var option in StyleOption.All)
        {
            bool include = option.Section switch
            {
                "设备面板" => useDevice,
                "播放栏" => useBar,
                "迷你视图" => useMini ?? useBar,
                "启动" => useLaunch,
                "窗口" => useWindow,
                "动画" => useMotion ?? useWindow,
                _ => false
            };
            if (include && Read(option) is { } value && option.Read(current) != value) current = option.Change(current, value);
        }
        return current;
    }

    public IEnumerable<string> Differences(DesktopPreferences p) =>
        StyleOption.All.Where(option => Read(option) is { } value && option.Read(p) != value).Select(o => o.Title);
}
