namespace Fourway.Core.Services;

internal sealed class TimetablePattern
{
    public int[] Stops = new int[0];
    public bool[] Board = new bool[0];
    public bool[] Alight = new bool[0];
    public readonly List<RaptorTrip> Trips = new List<RaptorTrip>();
}
