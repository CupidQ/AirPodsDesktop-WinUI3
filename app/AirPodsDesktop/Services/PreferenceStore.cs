using System.Text.Json;

namespace AirPodsDesktop.Services;

internal sealed class PreferenceStore(string path)
{
    public static PreferenceStore ForDesktop() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AirPodsDesktop", "desktop.json"));

    public enum State { Ready, Invalid, Newer, Unavailable }
    public State Status { get; private set; }

    public DesktopPreferences Load()
    {
        try
        {
            Status = State.Ready;
            var bytes = File.ReadAllBytes(path);
            return Decode(bytes);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return new(); }
        catch (JsonException) { Status = State.Invalid; }
        catch (NotSupportedException) { Status = State.Newer; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Status = State.Unavailable; }
        return new();
    }

    private static DesktopPreferences Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(System.Text.Encoding.UTF8.Preamble)) bytes = bytes[3..];
        var result = JsonSerializer.Deserialize<DesktopPreferences>(bytes) ?? throw new JsonException();
        if (result.Schema > 1) throw new NotSupportedException();
        if (result.Schema < 1) throw new JsonException();
        return result.Validated();
    }

    public void Save(DesktopPreferences options)
    {
        if (Status != State.Ready) throw new IOException("桌面设置暂时只读，请在个性化中检查。");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(options));
            File.Move(temp, path, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
