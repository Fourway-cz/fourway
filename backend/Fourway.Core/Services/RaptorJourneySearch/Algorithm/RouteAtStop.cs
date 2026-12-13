namespace Fourway.Core.Services;

internal sealed class RouteAtStop
{
    public int Route { get; }
    public int Position { get; }

    public RouteAtStop(int route, int position)
    {
        Route = route;
        Position = position;
    }
}
