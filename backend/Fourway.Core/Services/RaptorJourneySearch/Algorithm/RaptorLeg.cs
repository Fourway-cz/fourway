namespace Fourway.Core.Services.RaptorJourneySearch.Algorithm;

internal sealed class RaptorLeg
{
    public RaptorLegType Type { get; }
    public int FromStop { get; }
    public int ToStop { get; }
    public int Departure { get; }
    public int Arrival { get; }

    // jen u jízdy vozidlem, pěší úsek nemá trasu ani spoj.
    public RaptorRoute? Route { get; }
    public RaptorTrip? Trip { get; }
    public int BoardPos { get; }
    public int AlightPos { get; }

    public RaptorLeg(
        RaptorLegType type,
        int fromStop,
        int toStop,
        int departure,
        int arrival,
        RaptorRoute? route = null,
        RaptorTrip? trip = null,
        int boardPos = 0,
        int alightPos = 0)
    {
        Type = type;
        FromStop = fromStop;
        ToStop = toStop;
        Departure = departure;
        Arrival = arrival;
        Route = route;
        Trip = trip;
        BoardPos = boardPos;
        AlightPos = alightPos;
    }
}
