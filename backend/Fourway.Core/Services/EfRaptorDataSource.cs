using System.Diagnostics.CodeAnalysis;
using Fourway.Core.Infrastructure.Database;
using Fourway.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Route = Fourway.Core.Models.Route;

namespace Fourway.Core.Services;

/// <summary>
/// Načítá jízdní řády z databáze pro <see cref="RaptorJourneySearchService"/>.
/// Je určen pro singleton: každé načtení běží ve vlastním scope s vlastním
/// <see cref="AppDbContext"/>, takže cachovaná data nezávisí na životnosti requestu.
/// </summary>
public sealed class EfRaptorDataSource(IServiceScopeFactory scopeFactory) : IRaptorDataSource
{
    private static readonly TimeSpan StopsCacheLifetime = TimeSpan.FromMinutes(15);

    private sealed record StopsCache(IReadOnlyList<Stop> Stops, DateTime LoadedUtc);

    private readonly SemaphoreSlim _stopsLock = new(1, 1);
    private StopsCache? _stopsCache;

    public async Task<IReadOnlyList<Stop>> GetStopsAsync(CancellationToken ct)
    {
        if (TryGetFreshStops(out IReadOnlyList<Stop>? cached))
            return cached;

        await _stopsLock.WaitAsync(ct);

        try
        {
            if (TryGetFreshStops(out cached))
                return cached;

            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
            AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            List<Stop> stops = await db.Stops
                .AsNoTracking()
                .ToListAsync(ct);

            _stopsCache = new StopsCache(stops, DateTime.UtcNow);
            return stops;
        }
        finally
        {
            _stopsLock.Release();
        }
    }

    private bool TryGetFreshStops([NotNullWhen(true)] out IReadOnlyList<Stop>? stops)
    {
        StopsCache? cache = _stopsCache;

        if (cache is not null && DateTime.UtcNow - cache.LoadedUtc < StopsCacheLifetime)
        {
            stops = cache.Stops;
            return true;
        }

        stops = null;
        return false;
    }

    public async Task<IReadOnlyList<TripSchedule>> GetTripsAsync(DateOnly serviceDate, CancellationToken ct)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // IsActiveOn a IsValidOn obsahují aplikační logiku kalendáře,
        // proto se vyhodnotí až po načtení příslušných entit.
        List<Service> services = await db.Services
            .AsNoTracking()
            .Include(service => service.Patterns)
            .Include(service => service.Exceptions)
            .ToListAsync(ct);

        Guid[] serviceIds = services
            .Where(service => service.IsActiveOn(serviceDate))
            .Select(service => service.Id)
            .ToArray();

        if (serviceIds.Length == 0)
            return [];

        List<Route> routes = await db.Routes
            .AsNoTracking()
            .ToListAsync(ct);

        Dictionary<Guid, Route> validRoutes = routes
            .Where(route => route.IsValidOn(serviceDate))
            .ToDictionary(route => route.Id);

        if (validRoutes.Count == 0)
            return [];

        Guid[] routeIds = validRoutes.Keys.ToArray();

        IQueryable<Trip> activeTripsQuery = db.Trips
            .AsNoTracking()
            .Where(trip => serviceIds.Contains(trip.ServiceId) && routeIds.Contains(trip.RouteId));

        List<Trip> trips = await activeTripsQuery.ToListAsync(ct);

        if (trips.Count == 0)
            return [];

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
            return [];

        Dictionary<Guid, List<StopTime>> stopTimesByTrip = stopTimes
            .GroupBy(stopTime => stopTime.TripId)
            .ToDictionary(group => group.Key, group => group.ToList());

        List<RouteIdsInfo> routeInfos = await db.RouteIdsInfos
            .AsNoTracking()
            .Where(info => usedRouteIdsQuery.Contains(info.RouteId))
            .ToListAsync(ct);

        Dictionary<Guid, List<RouteIdsInfo>> infosByRoute = routeInfos
            .GroupBy(info => info.RouteId)
            .ToDictionary(group => group.Key, group => group.ToList());

        List<TripSchedule> result = new(trips.Count);

        foreach (Trip trip in trips)
        {
            if (!stopTimesByTrip.TryGetValue(trip.Id, out List<StopTime>? tripStopTimes) ||
                !validRoutes.TryGetValue(trip.RouteId, out Route? route))
                continue;

            IReadOnlyList<RouteIdsInfo> idsInfos = infosByRoute.TryGetValue(route.Id, out List<RouteIdsInfo>? foundInfos)
                ? foundInfos
                : [];

            int[] arrivals = new int[tripStopTimes.Count];
            int[] departures = new int[tripStopTimes.Count];

            for (int i = 0; i < tripStopTimes.Count; i++)
            {
                TimeSpan? arrival = tripStopTimes[i].ArrivalTime;
                TimeSpan? departure = tripStopTimes[i].DepartureTime;

                arrivals[i] = (int)(arrival ?? departure ?? TimeSpan.Zero).TotalSeconds;
                departures[i] = (int)(departure ?? arrival ?? TimeSpan.Zero).TotalSeconds;
            }

            // CanBoard / CanAlight zůstávají null (nastoupit i vystoupit lze všude).
            // Pokud StopTime nese informaci o nástupu/výstupu, předej ji sem.
            result.Add(new TripSchedule(trip, route, idsInfos, tripStopTimes, arrivals, departures));
        }

        return result;
    }

    // Přestupy mezi zastávkami zatím nejsou: výchozí GetTransfersAsync vrací prázdný seznam.
}