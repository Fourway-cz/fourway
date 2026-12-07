namespace Fourway.Import.Normalization;

public sealed record NormalizedTripFeatures(
    bool WheelchairAccessible,
    bool BikesAllowed,
    bool LocalTransportExcluded);
