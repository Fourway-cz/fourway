namespace Fourway.Core.Services;

internal sealed class RaptorRoute
{
    public int[] Stops { get; }
    public bool[] CanBoard { get; }
    public bool[] CanAlight { get; }

    // Seřazené podle odjezdu; díky tomu jde v EarliestTrip použít binární hledání.
    public RaptorTrip[] Trips { get; }

    public RaptorRoute(int[] stops, bool[] canBoard, bool[] canAlight, RaptorTrip[] trips)
    {
        Stops = stops;
        CanBoard = canBoard;
        CanAlight = canAlight;
        Trips = trips;
    }
}
