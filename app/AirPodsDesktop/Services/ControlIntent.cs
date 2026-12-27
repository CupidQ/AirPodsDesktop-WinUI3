namespace AirPodsDesktop.Services;

/// <summary>Captures what the user saw. The native worker checks Revision at dispatch.</summary>
internal readonly record struct ControlIntent(ControlSnapshot Before, uint Setting, uint Value)
{
    public static bool SameConnection(ControlSnapshot? before, ControlSnapshot current)
        => before is { Phase: "connected", ConnectionId: > 0, Device: not null } &&
           current.Phase == "connected" && current.ConnectionId == before.ConnectionId &&
           current.Device?.Path == before.Device.Path;

    public bool Allowed => SameConnection(Before, Before) && Before.Revision != 0 && Setting switch
    {
        0 => Before.ListeningMode != null && Value is >= 1 and <= 4 &&
             (Value != 4 || Before.AdaptiveSupported),
        1 => Before.ConversationAwareness != null && Value <= 1,
        2 => Before.OneEarAnc != null && Value <= 1,
        _ => false
    };

    public bool Confirmed(ControlSnapshot current)
        => Allowed && SameConnection(Before, current) && Setting switch
        {
            0 => current.ListeningMode == Value,
            1 => current.ConversationAwareness == (Value == 1),
            2 => current.OneEarAnc == (Value == 1),
            _ => false
        };

    public bool CanContinueScene(ControlSnapshot current) =>
        Setting == 0 && Value is 2 or 3 && Confirmed(current) &&
        Before.ConversationAwareness.HasValue && current.ConversationAwareness == Before.ConversationAwareness;
}

internal static class ControlChoice
{
    /// <summary>Never silently substitute a different paired device after a refresh.</summary>
    public static ControlEndpoint? Select(IReadOnlyList<ControlEndpoint> available, string? previous, string? connected)
    {
        if (previous != null || connected != null)
            return available.FirstOrDefault(endpoint => endpoint.Path == (previous ?? connected));
        return available.Count == 1 ? available[0] : null;
    }

    public static int? ActiveScene(ControlSnapshot? state) => state switch
    {
        { Phase: "connected", ListeningMode: 2, ConversationAwareness: false } => 2,
        { Phase: "connected", ListeningMode: 3, ConversationAwareness: true } => 3,
        _ => null
    };
}
