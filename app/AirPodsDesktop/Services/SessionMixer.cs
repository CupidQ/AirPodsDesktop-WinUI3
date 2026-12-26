namespace AirPodsDesktop.Services;

internal sealed record MixerEntry(OutputDevice Device, string Label, bool Active, bool System, uint ProcessId);
internal sealed record MixerReply(MixerEntry[] Sessions, string? Error);
