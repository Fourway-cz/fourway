using Fourway.Core.Models;

namespace Fourway.Import.Normalization;

public sealed record NormalizedRoute(
    string LicenseNumber,
    short Variant,
    DateOnly ValidFrom,
    DateOnly? ValidTo,
    string Name,
    RouteLineType LineType,
    VehicleMode VehicleMode,
    bool OneWay,
    string? LicenseRef,
    DateOnly? LicenseValidFrom,
    DateOnly? LicenseValidTo,
    string? ApprovingAuthority,
    string? AgencyIco,
    int AgencyBranchNumber,
    short? GtfsRouteType = null,
    string? PublicNumber = null);
