namespace Fourway.Core.Services.RaptorJourneySearch.Algorithm;

internal sealed class RaptorJourney
{
    public int Transfers { get; }
    public int Departure { get; }
    public int Arrival { get; }
    public IReadOnlyList<RaptorLeg> Legs { get; }

    public RaptorJourney(int transfers, int departure, int arrival, IReadOnlyList<RaptorLeg> legs)
    {
        Transfers = transfers;
        Departure = departure;
        Arrival = arrival;
        Legs = legs;
    }
}
