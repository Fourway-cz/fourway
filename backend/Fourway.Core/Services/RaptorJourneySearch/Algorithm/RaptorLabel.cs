namespace Fourway.Core.Services.RaptorJourneySearch.Algorithm;

// Uzel stromu nalezené cesty.
internal sealed class RaptorLabel
{
    public int Arrival { get; }
    public int Rides { get; }
    public RaptorLabel? Parent { get; }
    public RaptorLeg? Leg { get; }

    public RaptorLabel(int arrival, int rides, RaptorLabel? parent, RaptorLeg? leg)
    {
        Arrival = arrival;
        Rides = rides;
        Parent = parent;
        Leg = leg;
    }
}
