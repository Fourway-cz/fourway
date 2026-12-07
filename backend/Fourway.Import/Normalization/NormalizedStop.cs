namespace Fourway.Import.Normalization;

public sealed record NormalizedStop(
    string Municipality,
    string? MunicipalityPart,
    string? LocalityDetail,
    string DistrictCode,
    string CountryCode,
    bool HasPlatform,
    bool WheelchairAccessible,
    bool HasShelter,
    bool HasInfoBoard,
    bool HasLighting,
    double? Latitude = null,
    double? Longitude = null,
    string? LocationSource = null);
