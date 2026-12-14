namespace Itch.Bench;

public sealed record RunInfo(
    string Architecture,
    string InputPath,
    ulong WindowSeconds,
    int? Lanes = null,
    int? QueueCapacity = null,
    int? BatchSize = null);
