using Fourway.Core.Features.Stops;
using Fourway.Core.Features.Trips;
using Fourway.Core.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Fourway.Core.Services;

public sealed class TripRouteService(AppDbContext dbContext) : ITripRouteService
{
    public async Task<TripResponse?> GetByIdAsync(Guid tripId, CancellationToken ct = default)
    {
        var trip = await dbContext.Trips
            .FirstOrDefaultAsync(t => t.Id == tripId, ct);

        if (trip is null)
        {
            return null;
        }

        var route = await dbContext.Routes
            .FirstOrDefaultAsync(r => r.Id == trip.RouteId, ct);

        if (route is null)
        {
            return null;
        }

        var idsInfos = await dbContext.RouteIdsInfos
            .Where(i => i.RouteId == route.Id)
            .ToListAsync(ct);
        var stopTimes = await dbContext.StopTimes
            .Where(st => st.TripId == trip.Id)
            .OrderBy(st => st.StopSequence)
            .ToListAsync(ct);
        var stopIds = stopTimes.Select(st => st.StopId).Distinct().ToArray();
        var stops = await dbContext.Stops
            .Where(s => stopIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, ct);

        var idsInfo = idsInfos.FirstOrDefault(i => i.FullyIntegrated)
            ?? idsInfos.FirstOrDefault();
        var publicNumber = route.PublicNumber ?? idsInfo?.PublicNumber;

        return new TripResponse(
            trip.Id,
            route.Id,
            trip.TripNumber,
            trip.Direction,
            publicNumber ?? route.LicenseNumber,
            route.LicenseNumber,
            publicNumber,
            route.Name,
            route.LineType,
            route.VehicleMode,
            trip.WheelchairAccessible,
            trip.BikesAllowed,
            trip.LocalTransportExcluded,
            stopTimes.Select(stopTime => new TripRouteStopResponse(
                stops[stopTime.StopId].ToStopResponse(),
                stopTime.StopSequence,
                stopTime.StopKind,
                stopTime.PlatformCode,
                stopTime.ArrivalTime,
                stopTime.DepartureTime)).ToList());
    }
}