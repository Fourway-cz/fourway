namespace Fourway.Core.Services.RaptorJourneySearch.Algorithm;

internal sealed class Timetable
{
    public int StopCount { get; }
    public RaptorRoute[] Routes { get; }

    // Pro každou zastávku seznam míst, odkud lze nastoupit.
    public RouteAtStop[][] RoutesAtStop { get; }
    public Footpath[][] Footpaths { get; }

    // -1 = použij výchozí čas na přestup z RaptorOptions.
    public int[] TransferSeconds { get; }

    public Timetable(
        int stopCount,
        RaptorRoute[] routes,
        RouteAtStop[][] routesAtStop,
        Footpath[][] footpaths,
        int[] transferSeconds)
    {
        StopCount = stopCount;
        Routes = routes;
        RoutesAtStop = routesAtStop;
        Footpaths = footpaths;
        TransferSeconds = transferSeconds;
    }
}
