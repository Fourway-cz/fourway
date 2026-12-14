using Fourway.Core.Models;
using Route = Fourway.Core.Models.Route;

namespace Fourway.Core.Services.RaptorJourneySearch.Mapping;

internal interface IJourneyLookup
{
    Stop GetStop(int stopIndex);
    Trip GetTrip(int tripId);
    Route GetRoute(int tripId);
    IReadOnlyList<RouteIdsInfo> GetIdsInfos(int tripId);
    IReadOnlyList<StopTime> GetStopTimes(int tripId);
}
