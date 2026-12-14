namespace Fourway.Core.Services.RaptorJourneySearch.Algorithm;

internal sealed class TimetablePattern
{
    public int[] Stops = [];
    public bool[] Board = [];
    public bool[] Alight = [];
    public readonly List<RaptorTrip> Trips = [];
}
