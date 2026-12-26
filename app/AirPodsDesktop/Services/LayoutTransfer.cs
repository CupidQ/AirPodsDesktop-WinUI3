using System.Text.Json;
using System.Text.Json.Serialization;

namespace AirPodsDesktop.Services;

internal static class LayoutTransfer
{
    private const string Kind = "AirPodsDesktop.Layout";
    private sealed record Document(string Kind, int Version, AppearanceProfile Profile);
    private static readonly JsonSerializerOptions Format = new()
    {
        MaxDepth = 6, WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static byte[] Export(AppearanceProfile layout, bool includeName = false)
    {
        var safe = layout.Validated();
        if (!includeName) safe = safe with { Name = "导入布局" };
        return JsonSerializer.SerializeToUtf8Bytes(new Document(Kind, 1, safe), Format);
    }

    private const int MaxBytes = 32 * 1024;

    public static AppearanceProfile Import(ReadOnlySpan<byte> data)
    {
        if (data.Length > MaxBytes) throw new InvalidDataException("布局文件超过 32 KB。");
        if (data.StartsWith(System.Text.Encoding.UTF8.Preamble)) data = data[3..];
        try
        {
            var reader = new Utf8JsonReader(data, new JsonReaderOptions { MaxDepth = 6 });
            var seen = new HashSet<(int, string)>();
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.PropertyName && !seen.Add((reader.CurrentDepth, reader.GetString()!)))
                    throw new InvalidDataException("布局文件中存在重复字段。");
            }
            var doc = JsonSerializer.Deserialize<Document>(data, Format);
            if (doc is not { Kind: Kind, Version: 1, Profile: { } profile })
                throw new InvalidDataException("请选择受支持的 AirPods Desktop 布局文件。");
            if (string.IsNullOrWhiteSpace(profile.Name) || profile.Name.Length > 36 || profile.Name.Any(char.IsControl))
                throw new InvalidDataException("布局名称无效。");
            var result = profile.Validated();
            if (result.Values.Count == 0 || result.Values.Count != profile.Values.Count)
                throw new InvalidDataException("布局包含无效、未知或非外观字段。");
            return result;
        }
        catch (JsonException) { throw new InvalidDataException("布局文件格式错误。"); }
    }

    public static string AvailableName(string requested, IEnumerable<AppearanceProfile> existing)
    {
        var names = existing.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!names.Contains(requested)) return requested;
        for (int i = 2; ; ++i)
        {
            string suffix = $" ({i})";
            int len = Math.Min(requested.Length, 36 - suffix.Length);
            if (len > 0 && char.IsHighSurrogate(requested[len - 1])) len--;
            string candidate = requested[..len].TrimEnd() + suffix;
            if (!names.Contains(candidate)) return candidate;
        }
    }

    public static async Task<AppearanceProfile> ReadAsync(Stream input)
    {
        if (input.Length > MaxBytes) throw new InvalidDataException("布局文件超过 32 KB。");
        var data = new byte[checked((int)input.Length)];
        await input.ReadExactlyAsync(data);
        return Import(data);
    }
}
