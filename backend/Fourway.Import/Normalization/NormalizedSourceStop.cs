namespace Fourway.Import.Normalization;

public sealed record NormalizedSourceStop(
    int SourceStopNumber,
    NormalizedStop Stop,
    IReadOnlyList<string>? ExternalIds = null);
