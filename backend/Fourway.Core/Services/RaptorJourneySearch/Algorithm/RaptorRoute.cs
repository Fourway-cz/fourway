namespace Fourway.Core.Services.RaptorJourneySearch.Algorithm;

internal sealed class RaptorRoute
{
    public int[] Stops { get; }
    public bool[] CanBoard { get; }
    public bool[] CanAlight { get; }

    // Seřazené podle odjezdu
    public RaptorTrip[] Trips { get; }
    public RaptorRoute(int[] stops, bool[] canBoard, bool[] canAlight, RaptorTrip[] trips)
    {
        Stops = stops;
        CanBoard = canBoard;
        CanAlight = canAlight;
        Trips = trips;
    }
}
