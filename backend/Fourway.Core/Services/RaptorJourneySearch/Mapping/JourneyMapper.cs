using Fourway.Core.Models;
using Fourway.Core.Services.RaptorJourneySearch.Algorithm;

namespace Fourway.Core.Services.RaptorJourneySearch.Mapping;

internal sealed class JourneyMapper
{
    private readonly IJourneyLookup _lookup;

    public JourneyMapper(IJourneyLookup lookup) => _lookup = lookup;

    // Journey zná jen jízdy. Pěší přesuny jsou proto implicitní
    // (další jízda začíná na jiné zastávce) a cesta bez jediné jízdy se nemapuje.
    public Journey? Map(RaptorJourney journey, DateOnly serviceDate)
    {
        DateTime midnight = serviceDate.ToDateTime(TimeOnly.MinValue);
        List<Leg> legs = [];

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

        List<LegStop> stops = [];

        // Jen úsek, který cestující opravdu jede: od nástupu po výstup.
        for (int i = leg.BoardPos; i <= leg.AlightPos; i++)
        {
            DateTime? arrival = i == leg.BoardPos
                ? null
                : midnight.AddSeconds(trip.Arr[i]);

            DateTime? departure = i == leg.AlightPos
                ? null
                : midnight.AddSeconds(trip.Dep[i]);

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
            stops[0].Stop,
            stops[^1].Stop,
            stops,
            midnight.AddSeconds(leg.Departure),
            midnight.AddSeconds(leg.Arrival));
    }
}
