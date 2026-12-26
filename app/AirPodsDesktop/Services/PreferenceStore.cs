using System.Text.Json;

namespace AirPodsDesktop.Services;

internal sealed class PreferenceStore(string path)
{
    public static PreferenceStore ForDesktop() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AirPodsDesktop", "desktop.json"));

    public enum State { Ready, Invalid, Newer, Unavailable, Oversized, Changed }
    public State Status { get; private set; }

    private byte[]? _loaded;
    private bool _initialized;

    public DesktopPreferences Load()
    {
        try
        {
            Status = State.Ready;
            _initialized = true;
            _loaded = null;
            _loaded = ReadBytes(path);
            return Decode(_loaded);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return new(); }
        catch (InvalidDataException) { Status = State.Oversized; }
        catch (JsonException) { Status = State.Invalid; }
        catch (NotSupportedException) { Status = State.Newer; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Status = State.Unavailable; }
        // Never silently resume recording or exposing media when we cannot read consent.
        return new()
        {
            ConcealTracks = true, NoCovers = true, PauseOnly = true,
            DisabledModules = ["events", "shortsignal", "duration", "trend", "signal", "power", "wear", "charge",
                "indicator", "mediaInfo", "player", "journal", "notices"]
        };
    }

    private const int ByteLimit = 1024 * 1024;

    private static byte[] ReadBytes(string source)
    {
        using var stream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (stream.Length > ByteLimit) throw new InvalidDataException("设置文件超过 1 MB。");
        byte[] data = new byte[checked((int)stream.Length)];
        stream.ReadExactly(data);
        return data;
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
        var bytes = JsonSerializer.SerializeToUtf8Bytes(options);
        using var guard = LockCurrent();
        if (_loaded != null && bytes.AsSpan().SequenceEqual(_loaded)) return;
        WriteBytes(path, bytes);
        _loaded = bytes;
    }

    // An unreadable original is preserved on explicit reset. Never discard newer schemas.
    public DesktopPreferences ResetCorruptFile()
    {
        if (Status != State.Invalid || _loaded == null) throw new IOException("当前文件无法重置。");
        using var guard = LockCurrent();
        var original = path + "." + Guid.NewGuid().ToString("N") + ".invalid";
        var defaults = new DesktopPreferences();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(defaults);
        File.Copy(path, original, overwrite: false);
        WriteBytes(path, bytes);
        _loaded = bytes;
        Status = State.Ready;
        return defaults;
    }

    private FileStream LockCurrent()
    {
        var guard = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite,
            FileShare.None, 1, FileOptions.DeleteOnClose);
        try
        {
            byte[]? disk;
            try { disk = ReadBytes(path); }
            catch (FileNotFoundException) { disk = null; }
            if (!_initialized || (disk == null) != (_loaded == null) || !disk.AsSpan().SequenceEqual(_loaded))
            {
                Status = State.Changed;
                throw new IOException("另一处已修改设置，请在个性化中重新载入。");
            }
            return guard;
        }
        catch
        {
            guard.Dispose();
            throw;
        }
    }

    private static void WriteBytes(string target, byte[] bytes)
    {
        if (bytes.Length > ByteLimit) throw new IOException("配置太大，本次更改未保存。");
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes);
                file.Flush(flushToDisk: true);
            }
            File.Move(temp, target, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
