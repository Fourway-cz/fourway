namespace Fourway.Import.Normalization;

public sealed record NormalizedImportPackage(
    string SourceName,
    string SourcePath,
    string FileHash,
    string SourceVersion,
    DateOnly? ExportedOn,
    IReadOnlyList<NormalizedAgency> Agencies,
    NormalizedRoute Route,
    IReadOnlyList<NormalizedSourceStop> Stops,
    IReadOnlyList<NormalizedRouteStop> RouteStops,
    IReadOnlyList<NormalizedTrip> Trips,
    IReadOnlyList<NormalizedRouteIdsInfo> RouteIdsInfo,
    int SourceStopTimeCount,
    bool AllowPublicRouteMatch = false);
