using Fourway.Core.Models;

namespace Fourway.Import.Normalization;

public sealed record NormalizedTrip(
    int TripNumber,
    Service Service,
    NormalizedTripFeatures Features,
    int SkippedPassThroughStopTimes,
    IReadOnlyList<NormalizedStopTime> StopTimes,
    string? ExternalId = null);
