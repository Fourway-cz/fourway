using Fourway.Core.Models;
using Route = Fourway.Core.Models.Route;

namespace Fourway.Core.Services;

internal sealed class JourneyMapper
{
    private readonly IJourneyLookup _lookup;

    public JourneyMapper(IJourneyLookup lookup)
    {
        _lookup = lookup;
    }

    // Doménový Journey zná jen jízdy. Pěší přesuny jsou proto implicitní
    // (další jízda začíná na jiné zastávce) a cesta bez jediné jízdy se nemapuje.
    public Journey? Map(RaptorJourney journey, DateOnly serviceDate)
    {
        DateTime midnight = serviceDate.ToDateTime(TimeOnly.MinValue);
        List<Leg> legs = new List<Leg>();

        foreach (RaptorLeg leg in journey.Legs)
        {
            if (leg.Type == RaptorLegType.Ride && leg.Route != null && leg.Trip != null)
                legs.Add(MapLeg(leg, leg.Route, leg.Trip, midnight));
        }

        if (legs.Count == 0)
            return null;

        Stop fromStop = legs[0].FromStop;
        Stop toStop = legs[legs.Count - 1].ToStop;

        return new Journey(fromStop, toStop, legs);
    }

    private Leg MapLeg(
        RaptorLeg leg,
        RaptorRoute route,
        RaptorTrip trip,
        DateTime midnight)
    {
        int tripId = trip.Id;

        IReadOnlyList<StopTime> stopTimes = _lookup.GetStopTimes(tripId);

        if (stopTimes.Count != route.Stops.Length)
        {
            throw new InvalidOperationException(
                "Spoj " + tripId + ": v RAPTORu má " + route.Stops.Length +
                " zastávek, ale GetStopTimes vrátil " + stopTimes.Count + ".");
        }

        int last = route.Stops.Length - 1;
        List<LegStop> stops = new List<LegStop>();

        for (int i = 0; i <= last; i++)
        {
            DateTime? arrival = null;
            DateTime? departure = null;

            if (i > 0)
                arrival = midnight.AddSeconds(trip.Arr[i]);

            if (i < last)
                departure = midnight.AddSeconds(trip.Dep[i]);

            stops.Add(new LegStop(
                _lookup.GetStop(route.Stops[i]),
                stopTimes[i],
                arrival,
                departure));
        }

        return new Leg(
            _lookup.GetTrip(tripId),
            _lookup.GetRoute(tripId),
            _lookup.GetIdsInfos(tripId),
            stops[leg.BoardPos].Stop,
            stops[leg.AlightPos].Stop,
            stops,
            midnight.AddSeconds(leg.Departure),
            midnight.AddSeconds(leg.Arrival));
    }
}
