namespace Fourway.Core.Infrastructure.Realtime;

public enum RealtimeSnapshotStatus
{
    Unavailable,
    Fresh,
    Stale
}

public sealed record RealtimeVehicleSnapshot(
    RealtimeSnapshotStatus Status,
    DateTimeOffset? ProviderTimestamp,
    DateTimeOffset? ProviderLastModified,
    DateTimeOffset? RetrievedAt,
    DateTimeOffset? LastCheckedAt,
    List<RealtimeVehicle> Vehicles)
{
    public static RealtimeVehicleSnapshot Unavailable(DateTimeOffset? lastCheckedAt = null) =>
        new(
            RealtimeSnapshotStatus.Unavailable,
            null,
            null,
            null,
            lastCheckedAt,
            []);
}

public sealed record RealtimeVehicle(
    string EntityId,
    string? VehicleId,
    string? VehicleLabel,
    string? LicensePlate,
    string? TripId,
    string? RouteId,
    string? TripShortName,
    string? RealtimeTripId,
    string? CommercialModeId,
    string? ScheduleRelationship,
    string? TripStartTime,
    string? TripStartDate,
    uint? DirectionId,
    double Latitude,
    double Longitude,
    float? Bearing,
    double? OdometerMeters,
    float? SpeedMetersPerSecond,
    DateTimeOffset? PositionTimestamp,
    uint? CurrentStopSequence,
    string? StopId,
    string? CurrentStatus,
    string? CongestionLevel,
    string? OccupancyStatus,
    uint? OccupancyPercentage,
    bool? OvapiWheelchairAccessible,
    string? VehicleWheelchairAccessibility,
    string? VehicleType,
    string? VehicleHeadsign,
    int? DelaySeconds,
    List<RealtimeCarriage> Carriages);

public sealed record RealtimeCarriage(
    string? Id,
    string? Label,
    string? OccupancyStatus,
    int? OccupancyPercentage,
    uint? Sequence);
