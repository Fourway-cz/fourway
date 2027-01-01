using System.Globalization;

namespace Fourway.Core.Infrastructure.Realtime;

public readonly record struct RealtimeBoundingBox(
    double North,
    double West,
    double South,
    double East)
{
    public const double PaddingRatio = 0.10;

    public static bool TryParse(string? value, out RealtimeBoundingBox bounds)
    {
        bounds = default;
        var parts = value?.Split(',', StringSplitOptions.TrimEntries);
        if (parts is not { Length: 4 }
            || !TryParseCoordinate(parts[0], out var north)
            || !TryParseCoordinate(parts[1], out var west)
            || !TryParseCoordinate(parts[2], out var south)
            || !TryParseCoordinate(parts[3], out var east)
            || north is < -90 or > 90
            || south is < -90 or > 90
            || west is < -180 or > 180
            || east is < -180 or > 180
            || north <= south
            || west >= east)
        {
            return false;
        }

        bounds = new RealtimeBoundingBox(north, west, south, east);
        return true;
    }

    public RealtimeBoundingBox WithPadding()
    {
        var latitudePadding = (North - South) * PaddingRatio;
        var longitudePadding = (East - West) * PaddingRatio;

        return new RealtimeBoundingBox(
            Math.Min(90, North + latitudePadding),
            Math.Max(-180, West - longitudePadding),
            Math.Max(-90, South - latitudePadding),
            Math.Min(180, East + longitudePadding));
    }

    public bool Contains(double latitude, double longitude) =>
        latitude >= South
        && latitude <= North
        && longitude >= West
        && longitude <= East;

    private static bool TryParseCoordinate(string value, out double coordinate) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out coordinate)
        && double.IsFinite(coordinate);
}
