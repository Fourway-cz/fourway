using Fourway.Core.Features.Stops;
using Fourway.Core.Models;

namespace Fourway.Core.Features.Journeys;

public record JourneyResponse(
    DateTime DepartureTime,
    DateTime ArrivalTime,
    TimeSpan Duration,
    IReadOnlyList<FullJourneyLegResponse> Legs);

public record JourneyLegResponse(
    Guid TripId,
    string RouteNumber,
    string LicenseNumber,
    string? PublicNumber,
    string RouteName,
    RouteLineType LineType,
    VehicleMode VehicleMode,
    DateTime DepartureTime,
    DateTime ArrivalTime,
    TimeSpan Duration);

public record FullJourneyLegResponse(
    Guid TripId,
    string RouteNumber,
    string LicenseNumber,
    string? PublicNumber,
    string RouteName,
    RouteLineType LineType,
    VehicleMode VehicleMode,
    DateTime DepartureTime,
    DateTime ArrivalTime,
    TimeSpan Duration,
    IReadOnlyList<JourneyLegStopResponse> Stops)
    : JourneyLegResponse(
        TripId,
        RouteNumber,
        LicenseNumber,
        PublicNumber,
        RouteName,
        LineType,
        VehicleMode,
        DepartureTime,
        ArrivalTime,
        Duration);

public record JourneyLegStopResponse(
    StopResponse Stop,
    int StopSequence,
    StopKind StopKind,
    string? PlatformCode,
    DateTime? ArrivalTime,
    DateTime? DepartureTime);