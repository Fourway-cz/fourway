using Fourway.Core.Infrastructure.Database;
using Fourway.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Route = Fourway.Core.Models.Route;

namespace Fourway.Core.Services;

// Singleton: každé načtení si vytvoří vlastní scope s vlastním AppDbContext.
public sealed class EfRaptorDataSource : IRaptorDataSource
{
    private static readonly TimeSpan StopsCacheLifetime = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly SemaphoreSlim _stopsLock = new SemaphoreSlim(1, 1);

    private IReadOnlyList<Stop>? _cachedStops;
    private DateTime _cachedStopsTime = DateTime.MinValue;

    public EfRaptorDataSource(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<IReadOnlyList<Stop>> GetStopsAsync(CancellationToken ct)
    {
        await _stopsLock.WaitAsync(ct);

        try
        {
            if (_cachedStops != null &&
                DateTime.UtcNow - _cachedStopsTime < StopsCacheLifetime)
            {
                return _cachedStops;
            }

            await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
            AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            List<Stop> stops = await db.Stops
                .AsNoTracking()
                .ToListAsync(ct);

            _cachedStops = stops;
            _cachedStopsTime = DateTime.UtcNow;

            return stops;
        }
        finally
        {
            _stopsLock.Release();
        }
    }

    public async Task<IReadOnlyList<TripSchedule>> GetTripsAsync(
        DateOnly serviceDate,
        CancellationToken ct)
    {
        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // IsActiveOn a IsValidOn obsahují aplikační logiku kalendáře,
        // proto se vyhodnotí až po načtení příslušných entit.
        List<Service> services = await db.Services
            .AsNoTracking()
            .Include(service => service.Patterns)
            .Include(service => service.Exceptions)
            .ToListAsync(ct);

        List<Guid> serviceIds = new List<Guid>();

        foreach (Service service in services)
        {
            if (service.IsActiveOn(serviceDate))
                serviceIds.Add(service.Id);
        }

        if (serviceIds.Count == 0)
            return new List<TripSchedule>();

        List<Route> routes = await db.Routes
            .AsNoTracking()
            .ToListAsync(ct);

        Dictionary<Guid, Route> validRoutes = new Dictionary<Guid, Route>();

        foreach (Route route in routes)
        {
            if (route.IsValidOn(serviceDate))
                validRoutes[route.Id] = route;
        }

        if (validRoutes.Count == 0)
            return new List<TripSchedule>();

        Guid[] routeIds = new List<Guid>(validRoutes.Keys).ToArray();

        IQueryable<Trip> activeTripsQuery = db.Trips
            .AsNoTracking()
            .Where(trip => serviceIds.Contains(trip.ServiceId) && routeIds.Contains(trip.RouteId));

        List<Trip> trips = await activeTripsQuery.ToListAsync(ct);

        if (trips.Count == 0)
            return new List<TripSchedule>();

        // Poddotazy místo velkých polí ID: neplýtvají SQL parametry u velkých jízdních řádů.
        IQueryable<Guid> activeTripIdsQuery = activeTripsQuery.Select(trip => trip.Id);
        IQueryable<Guid> usedRouteIdsQuery = activeTripsQuery.Select(trip => trip.RouteId).Distinct();

        List<StopTime> stopTimes = await db.StopTimes
            .AsNoTracking()
            .Where(stopTime => activeTripIdsQuery.Contains(stopTime.TripId) &&
                               stopTime.StopKind == StopKind.Stops &&
                               (stopTime.ArrivalTime != null || stopTime.DepartureTime != null))
            .OrderBy(stopTime => stopTime.TripId)
            .ThenBy(stopTime => stopTime.StopSequence)
            .ToListAsync(ct);

        if (stopTimes.Count == 0)
            return new List<TripSchedule>();

        Dictionary<Guid, List<StopTime>> stopTimesByTrip = new Dictionary<Guid, List<StopTime>>();

        foreach (StopTime stopTime in stopTimes)
        {
            List<StopTime>? list;

            if (!stopTimesByTrip.TryGetValue(stopTime.TripId, out list))
            {
                list = new List<StopTime>();
                stopTimesByTrip.Add(stopTime.TripId, list);
            }

            list.Add(stopTime);
        }

        List<RouteIdsInfo> routeInfos = await db.RouteIdsInfos
            .AsNoTracking()
            .Where(info => usedRouteIdsQuery.Contains(info.RouteId))
            .ToListAsync(ct);

        Dictionary<Guid, List<RouteIdsInfo>> infosByRoute =
            new Dictionary<Guid, List<RouteIdsInfo>>();

        foreach (RouteIdsInfo info in routeInfos)
        {
            List<RouteIdsInfo>? list;

            if (!infosByRoute.TryGetValue(info.RouteId, out list))
            {
                list = new List<RouteIdsInfo>();
                infosByRoute.Add(info.RouteId, list);
            }

            list.Add(info);
        }

        List<TripSchedule> result = new List<TripSchedule>(trips.Count);

        foreach (Trip trip in trips)
        {
            List<StopTime>? tripStopTimes;
            Route? route;

            if (!stopTimesByTrip.TryGetValue(trip.Id, out tripStopTimes) ||
                !validRoutes.TryGetValue(trip.RouteId, out route))
            {
                continue;
            }

            List<RouteIdsInfo>? foundInfos;
            IReadOnlyList<RouteIdsInfo> idsInfos;

            if (infosByRoute.TryGetValue(route.Id, out foundInfos))
                idsInfos = foundInfos;
            else
                idsInfos = new List<RouteIdsInfo>();

            int[] arrivals = new int[tripStopTimes.Count];
            int[] departures = new int[tripStopTimes.Count];

            for (int i = 0; i < tripStopTimes.Count; i++)
            {
                TimeSpan? arrival = tripStopTimes[i].ArrivalTime;
                TimeSpan? departure = tripStopTimes[i].DepartureTime;

                TimeSpan arrivalValue = arrival ?? departure ?? TimeSpan.Zero;
                TimeSpan departureValue = departure ?? arrival ?? TimeSpan.Zero;

                arrivals[i] = (int)arrivalValue.TotalSeconds;
                departures[i] = (int)departureValue.TotalSeconds;
            }

            // CanBoard a CanAlight zůstávají null (nastoupit i vystoupit lze všude).
            result.Add(new TripSchedule(trip, route, idsInfos, tripStopTimes, arrivals, departures));
        }

        return result;
    }

}
