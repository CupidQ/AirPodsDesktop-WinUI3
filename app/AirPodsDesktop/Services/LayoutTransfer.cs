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
}
