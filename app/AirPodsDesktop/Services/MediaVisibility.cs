namespace AirPodsDesktop.Services;

/// <summary>Protect all media surfaces without changing persisted defaults.</summary>
internal sealed class MediaVisibility
{
    public bool Enabled { get; private set; }
    public bool Shield { get; private set; }
    public bool Concealed { get; private set; }
    public int Version { get; private set; }
    public bool CanReveal => Enabled && !Shield;
    public bool ShowByDefault => CanReveal && !Concealed;

    public bool Configure(bool enabled, bool concealed, bool shield)
    {
        if ((Enabled, Concealed, Shield) == (enabled, concealed, shield)) return false;
        (Enabled, Concealed, Shield) = (enabled, concealed, shield);
        Version++;
        return true;
    }

    public bool CanShow(int version, bool explicitReveal = false) =>
        version == Version && CanReveal && (explicitReveal || !Concealed);
}
