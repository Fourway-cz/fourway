using Fourway.Core.Models;
using Fourway.Core.Services.RaptorJourneySearch.Mapping;
using Route = Fourway.Core.Models.Route;

namespace Fourway.Core.Services.RaptorJourneySearch;

internal sealed class RaptorDayLookup : IJourneyLookup
{
    private readonly IReadOnlyList<Stop> _stops;
    private readonly IReadOnlyList<TripSchedule> _trips;

    public RaptorDayLookup(IReadOnlyList<Stop> stops, IReadOnlyList<TripSchedule> trips)
    {
        _stops = stops;
        _trips = trips;
    }

    public Stop GetStop(int stopIndex)
    {
        return _stops[stopIndex];
    }

    public Trip GetTrip(int tripId)
    {
        return _trips[tripId].Trip;
    }

    public Route GetRoute(int tripId)
    {
        return _trips[tripId].Route;
    }

    public IReadOnlyList<RouteIdsInfo> GetIdsInfos(int tripId)
    {
        return _trips[tripId].IdsInfos;
    }

    public IReadOnlyList<StopTime> GetStopTimes(int tripId)
    {
        return _trips[tripId].StopTimes;
    }
}
