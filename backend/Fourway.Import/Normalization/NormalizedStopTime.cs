using Fourway.Core.Models;

namespace Fourway.Import.Normalization;

public sealed record NormalizedStopTime(
    int RouteStopSequence,
    string? PlatformCode,
    TimeSpan? ArrivalTime,
    TimeSpan? DepartureTime,
    TimeSpan? ArrivalTimeMax,
    TimeSpan? DepartureTimeMax,
    StopKind StopKind,
    bool RequestStop,
    bool BoardFront,
    int? TariffKm,
    int? ActualKm);
