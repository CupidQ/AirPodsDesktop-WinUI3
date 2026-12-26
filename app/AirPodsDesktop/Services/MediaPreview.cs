namespace AirPodsDesktop.Services;

internal sealed record MediaCaption(string Title, string Artist)
{
    public static MediaCaption From(string? title, string? artist)
    {
        static string Line(string? raw, int limit)
        {
            var line = (raw ?? "").Replace('\n', ' ').Replace('\r', ' ').Trim();
            if (line.Length <= limit) return line;
            return line[..(char.IsHighSurrogate(line[limit - 1]) ? limit - 1 : limit)] + "…";
        }
        string name = Line(title, 512);
        return new(name.Length == 0 ? "未提供标题" : name, Line(artist, 256));
    }
}

internal readonly record struct PreviewControls(bool Previous, bool Toggle, bool Next);

internal sealed record MediaFrame(MediaCaption Caption, MediaTimeline Time, string State, bool Playing,
    PreviewControls? Controls = null)
{
    public static readonly MediaFrame Missing = new(new("暂无播放内容", "请先在音乐应用中播放"), default, "等待播放", false, new PreviewControls());
    public static readonly MediaFrame Failed = new(new("暂时无法读取", "请检查播放器是否仍在运行"), default, "读取失败", false);
    public double Progress => Time.Available ? 100 * (Time.Position / Time.Duration) : 0;
    public string Clock => Time.Available ? $"{MediaTime.Format(Time.Position)} / {MediaTime.Format(Time.Duration)}" : "";
    public string Rate => Time.Rate > 0 && Math.Abs(Time.Rate - 1) > .001 ? $"  ·  {Time.Rate:0.##}×" : "";
}

/// <summary>In-memory, scoped to one visible preview. A progress tick does not need a metadata query.</summary>
internal sealed class MediaPreview
{
    private CancellationTokenSource? _request;
    private object? _source;
    private int _trackId;
    private long _readAt;
    private MediaCaption? _caption;
    public int Version { get; private set; }

    public MediaCaption? Cached(object source, int trackId, bool observed, long now)
    {
        if (!ReferenceEquals(_source, source) || _trackId != trackId) return null;
        long age = now - _readAt;
        return age >= 0 && age < (observed ? 30_000 : 3_000) ? _caption : null;
    }

    public void Remember(object source, int trackId, long now, MediaCaption caption)
    {
        _source = source;
        _trackId = trackId;
        _readAt = now;
        _caption = caption;
    }

    public void Clear()
    {
        Version++;
        var old = _request;
        _request = null;
        old?.Cancel();
        _source = _caption = null;
    }

    public async Task<MediaCaption?> ReadAsync(object source, int trackId, bool observed,
        Func<CancellationToken, Task<MediaCaption>> fetch, Func<bool> current)
    {
        if (!current()) return null;
        if (Cached(source, trackId, observed, Environment.TickCount64) is { } known) return known;
        if (_request != null) return null;
        int version = Version;
        using var request = _request = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        try
        {
            var value = await fetch(request.Token).WaitAsync(request.Token);
            if (request.IsCancellationRequested || Version != version || !current()) return null;
            Remember(source, trackId, Environment.TickCount64, value);
            return value;
        }
        catch (OperationCanceledException) when (version != Version) { return null; }
        finally { if (ReferenceEquals(_request, request)) _request = null; }
    }
}
