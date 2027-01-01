using Google.Protobuf;
using Fourway.Core.Infrastructure.Realtime;
using Microsoft.Extensions.Options;
using TransitRealtime;

namespace Fourway.Core.Infrastructure.Realtime.Pid;

public sealed class PidRealtimeDataProvider(
    HttpClient httpClient,
    IOptions<PidRealtimeOptions> options) : IRealtimeVehicleDataProvider
{
    private static readonly Uri FeedUri =
        new("https://api.golemio.cz/v2/vehiclepositions/gtfsrt/vehicle_positions.pb");
    private static readonly ExtensionRegistry PidExtensions = new()
    {
        GtfsRealtimeOVapiExtensions.OvapiTripdescriptor,
        GtfsRealtimeOVapiExtensions.OvapiVehiclePosition,
        GtfsRealtimeOVapiExtensions.OvapiTripUpdate,
        GtfsRealtimeOVapiExtensions.OvapiStopTimeUpdate,
        GtfsRealtimeOVapiExtensions.OvapiVehicleDescriptor
    };

    public async Task<RealtimeVehicleProviderResult> FetchAsync(
        DateTimeOffset? ifModifiedSince,
        CancellationToken cancellationToken)
    {
        var accessToken = options.Value.AccessToken;
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new InvalidOperationException("RealtimeData:Pid:AccessToken is not configured.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, FeedUri);
        request.Headers.Add("X-Access-Token", accessToken);
        if (ifModifiedSince.HasValue)
        {
            request.Headers.IfModifiedSince = ifModifiedSince;
        }

        using var response = await httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        var lastModified = response.Content.Headers.LastModified;
        if (response.StatusCode == System.Net.HttpStatusCode.NotModified)
        {
            return new RealtimeVehicleProviderUnchanged(lastModified ?? ifModifiedSince);
        }

        response.EnsureSuccessStatusCode();

        var feed = FeedMessage.Parser
            .WithExtensionRegistry(PidExtensions)
            .ParseFrom(await response.Content.ReadAsByteArrayAsync(cancellationToken));

        if (feed.Header is null)
        {
            throw new InvalidDataException("PID feed did not contain a GTFS-Realtime header.");
        }

        if (feed.Header.Incrementality == FeedHeader.Types.Incrementality.Differential)
        {
            throw new InvalidDataException(
                "PID returned a differential GTFS-Realtime feed, which is not supported.");
        }

        var vehicles = feed.Entity
            .Where(entity => entity.HasId
                && !entity.IsDeleted
                && entity.Vehicle?.Position is not null)
            .Select(ToRealtimeVehicle)
            .ToList();

        return new RealtimeVehicleProviderUpdated(
            lastModified,
            ToDateTimeOffset(feed.Header.HasTimestamp ? feed.Header.Timestamp : null),
            vehicles);
    }

    private static RealtimeVehicle ToRealtimeVehicle(FeedEntity entity)
    {
        var vehiclePosition = entity.Vehicle;
        var position = vehiclePosition.Position;
        var trip = vehiclePosition.Trip;
        var vehicle = vehiclePosition.Vehicle;

        var tripExtension = trip?.HasExtension(GtfsRealtimeOVapiExtensions.OvapiTripdescriptor) == true
            ? trip.GetExtension(GtfsRealtimeOVapiExtensions.OvapiTripdescriptor)
            : null;
        var positionExtension = vehiclePosition.HasExtension(
            GtfsRealtimeOVapiExtensions.OvapiVehiclePosition)
            ? vehiclePosition.GetExtension(GtfsRealtimeOVapiExtensions.OvapiVehiclePosition)
            : null;
        var vehicleExtension = vehicle?.HasExtension(
            GtfsRealtimeOVapiExtensions.OvapiVehicleDescriptor) == true
            ? vehicle.GetExtension(GtfsRealtimeOVapiExtensions.OvapiVehicleDescriptor)
            : null;

        return new RealtimeVehicle(
            entity.Id,
            vehicle is { HasId: true } ? vehicle.Id : null,
            vehicle is { HasLabel: true } ? vehicle.Label : null,
            vehicle is { HasLicensePlate: true } ? vehicle.LicensePlate : null,
            trip is { HasTripId: true } ? trip.TripId : null,
            trip is { HasRouteId: true } ? trip.RouteId : null,
            tripExtension is { HasTripShortName: true } ? tripExtension.TripShortName : null,
            tripExtension is { HasRealtimeTripId: true } ? tripExtension.RealtimeTripId : null,
            tripExtension is { HasCommercialModeId: true } ? tripExtension.CommercialModeId : null,
            trip is { HasScheduleRelationship: true } ? trip.ScheduleRelationship.ToString() : null,
            trip is { HasStartTime: true } ? trip.StartTime : null,
            trip is { HasStartDate: true } ? trip.StartDate : null,
            trip is { HasDirectionId: true } ? trip.DirectionId : null,
            position.Latitude,
            position.Longitude,
            position.HasBearing ? position.Bearing : null,
            position.HasOdometer ? position.Odometer : null,
            position.HasSpeed ? position.Speed : null,
            ToDateTimeOffset(vehiclePosition.HasTimestamp ? vehiclePosition.Timestamp : null),
            vehiclePosition.HasCurrentStopSequence ? vehiclePosition.CurrentStopSequence : null,
            vehiclePosition.HasStopId ? vehiclePosition.StopId : null,
            vehiclePosition.HasCurrentStatus ? vehiclePosition.CurrentStatus.ToString() : null,
            vehiclePosition.HasCongestionLevel ? vehiclePosition.CongestionLevel.ToString() : null,
            vehiclePosition.HasOccupancyStatus ? vehiclePosition.OccupancyStatus.ToString() : null,
            vehiclePosition.HasOccupancyPercentage ? vehiclePosition.OccupancyPercentage : null,
            vehicleExtension is { HasWheelchairAccessible: true }
                ? vehicleExtension.WheelchairAccessible
                : null,
            vehicle is { HasWheelchairAccessible: true }
                ? vehicle.WheelchairAccessible.ToString()
                : null,
            vehicleExtension is { HasVehicleType: true } ? vehicleExtension.VehicleType : null,
            vehicleExtension is { HasVehicleHeadsign: true } ? vehicleExtension.VehicleHeadsign : null,
            positionExtension is { HasDelay: true } ? positionExtension.Delay : null,
            vehiclePosition.MultiCarriageDetails
                .Select(carriage => new RealtimeCarriage(
                    carriage.HasId ? carriage.Id : null,
                    carriage.HasLabel ? carriage.Label : null,
                    carriage.HasOccupancyStatus ? carriage.OccupancyStatus.ToString() : null,
                    carriage.HasOccupancyPercentage ? carriage.OccupancyPercentage : null,
                    carriage.HasCarriageSequence ? carriage.CarriageSequence : null))
                .ToList());
    }

    private static DateTimeOffset? ToDateTimeOffset(ulong? unixSeconds) =>
        unixSeconds is { } seconds
            && seconds <= (ulong)DateTimeOffset.MaxValue.ToUnixTimeSeconds()
            ? DateTimeOffset.FromUnixTimeSeconds((long)seconds)
            : null;
}
