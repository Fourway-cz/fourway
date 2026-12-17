using Fourway.Core.Features.Stops;
using Fourway.Core.Models;

namespace Fourway.Core.Features.Trips;

public record TripResponse(
    Guid TripId,
    Guid RouteId,
    int TripNumber,
    TripDirection Direction,
    string RouteNumber,
    string LicenseNumber,
    string? PublicNumber,
    string RouteName,
    RouteLineType LineType,
    VehicleMode VehicleMode,
    bool WheelchairAccessible,
    bool BikesAllowed,
    bool LocalTransportExcluded,
    IReadOnlyList<TripRouteStopResponse> Stops);

public record TripRouteStopResponse(
    StopResponse Stop,
    int StopSequence,
    StopKind StopKind,
    string? PlatformCode,
    TimeSpan? ArrivalTime,
    TimeSpan? DepartureTime);