using System.Globalization;
using System.IO.Compression;

namespace Fourway.Import.Sources.Gtfs.Parsing;

/// <summary>
/// Parser statického GTFS feedu (jeden ZIP archiv s <c>.txt</c> soubory).
/// Čte únicamente statická data — realtime entity (vehicle positions,
/// trip updates) se nenachází v scope tohoto parseru.
/// </summary>
public static class GtfsFeedParser
{
    private static readonly string[] RequiredFiles =
        ["agency.txt", "routes.txt", "stops.txt", "stop_times.txt", "trips.txt"];

    public static GtfsFeed Parse(Stream zipStream, string archiveName, string fileHash)
    {
        var feed = new GtfsFeed
        {
            ArchiveName = archiveName,
            FileHash = fileHash
        };

        using var archive = new ZipArchive(zipStream, ZipArchiveMode.Read, leaveOpen: true);
        var entries = archive.Entries
            .Where(e => !string.IsNullOrEmpty(e.Name))
            .GroupBy(e => Path.GetFileName(e.Name), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var required in RequiredFiles)
        {
            if (!entries.ContainsKey(required))
            {
                throw new InvalidDataException(
                    $"GTFS archiv '{archiveName}' neobsahuje povinný soubor '{required}'.");
            }
        }

        foreach (var (fileName, entry) in entries)
        {
            using var stream = entry.Open();
            switch (fileName.ToLowerInvariant())
            {
                case "agency.txt":
                    feed.Agencies.AddRange(ParseAgencies(stream));
                    break;
                case "routes.txt":
                    feed.Routes.AddRange(ParseRoutes(stream));
                    break;
                case "stops.txt":
                    feed.Stops.AddRange(ParseStops(stream));
                    break;
                case "stop_times.txt":
                    feed.StopTimes.AddRange(ParseStopTimes(stream));
                    break;
                case "trips.txt":
                    feed.Trips.AddRange(ParseTrips(stream));
                    break;
                case "calendar.txt":
                    feed.Calendars.AddRange(ParseCalendars(stream));
                    break;
                case "calendar_dates.txt":
                    feed.CalendarDates.AddRange(ParseCalendarDates(stream));
                    break;
                case "feed_info.txt":
                    feed.FeedInfo = ParseFeedInfo(stream);
                    break;
            }
        }

        return feed;
    }

    private static IEnumerable<GtfsAgency> ParseAgencies(Stream stream)
    {
        foreach (var row in GtfsCsvReader.ReadRows(stream))
        {
            if (!row.TryGetValue("agency_id", out var id) || string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            yield return new GtfsAgency(
                id.Trim(),
                row.GetValueOrDefault("agency_name")?.Trim() ?? id.Trim(),
                NullIfEmpty(row, "agency_url"),
                NullIfEmpty(row, "agency_phone"),
                NullIfEmpty(row, "agency_email"));
        }
    }

    private static IEnumerable<GtfsRoute> ParseRoutes(Stream stream)
    {
        foreach (var row in GtfsCsvReader.ReadRows(stream))
        {
            if (!row.TryGetValue("route_id", out var id) || string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            var routeType = row.TryGetValue("route_type", out var rt) &&
                            int.TryParse(rt, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : 3;

            yield return new GtfsRoute(
                id.Trim(),
                row.GetValueOrDefault("agency_id")?.Trim() ?? string.Empty,
                NullIfEmpty(row, "route_short_name"),
                NullIfEmpty(row, "route_long_name"),
                routeType);
        }
    }

    private static IEnumerable<GtfsStop> ParseStops(Stream stream)
    {
        foreach (var row in GtfsCsvReader.ReadRows(stream))
        {
            if (!row.TryGetValue("stop_id", out var id) || string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            int? locationType = null;
            if (row.TryGetValue("location_type", out var lt) &&
                int.TryParse(lt, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedLt))
            {
                locationType = parsedLt;
            }

            int? wheelchair = null;
            if (row.TryGetValue("wheelchair_boarding", out var wb) &&
                int.TryParse(wb, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedWb))
            {
                wheelchair = parsedWb;
            }

            yield return new GtfsStop(
                id.Trim(),
                row.GetValueOrDefault("stop_name")?.Trim() ?? string.Empty,
                ParseDouble(row, "stop_lat"),
                ParseDouble(row, "stop_lon"),
                NullIfEmpty(row, "zone_id"),
                locationType,
                NullIfEmpty(row, "parent_station"),
                wheelchair);
        }
    }

    private static IEnumerable<GtfsStopTime> ParseStopTimes(Stream stream)
    {
        foreach (var row in GtfsCsvReader.ReadRows(stream))
        {
            if (!row.TryGetValue("trip_id", out var tripId) ||
                !row.TryGetValue("stop_id", out var stopId) ||
                string.IsNullOrWhiteSpace(tripId) ||
                string.IsNullOrWhiteSpace(stopId))
            {
                continue;
            }

            var sequence = row.TryGetValue("stop_sequence", out var sq) &&
                           int.TryParse(sq, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedSq)
                ? parsedSq
                : 0;

            yield return new GtfsStopTime(
                tripId.Trim(),
                NullIfEmpty(row, "arrival_time"),
                NullIfEmpty(row, "departure_time"),
                stopId.Trim(),
                sequence);
        }
    }

    private static IEnumerable<GtfsTrip> ParseTrips(Stream stream)
    {
        foreach (var row in GtfsCsvReader.ReadRows(stream))
        {
            if (!row.TryGetValue("trip_id", out var tripId) ||
                !row.TryGetValue("route_id", out var routeId) ||
                string.IsNullOrWhiteSpace(tripId) ||
                string.IsNullOrWhiteSpace(routeId))
            {
                continue;
            }

            yield return new GtfsTrip(
                routeId.Trim(),
                row.GetValueOrDefault("service_id")?.Trim() ?? string.Empty,
                tripId.Trim(),
                ParseInt(row, "direction_id"),
                ParseInt(row, "wheelchair_accessible"),
                ParseInt(row, "bikes_allowed"));
        }
    }

    private static IEnumerable<GtfsCalendar> ParseCalendars(Stream stream)
    {
        foreach (var row in GtfsCsvReader.ReadRows(stream))
        {
            if (!row.TryGetValue("service_id", out var id) || string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            var start = ParseGtfsDate(row.GetValueOrDefault("start_date"));
            var end = ParseGtfsDate(row.GetValueOrDefault("end_date"));
            if (start is null || end is null)
            {
                continue;
            }

            yield return new GtfsCalendar(
                id.Trim(),
                IsOne(row, "monday"),
                IsOne(row, "tuesday"),
                IsOne(row, "wednesday"),
                IsOne(row, "thursday"),
                IsOne(row, "friday"),
                IsOne(row, "saturday"),
                IsOne(row, "sunday"),
                start.Value,
                end.Value);
        }
    }

    private static IEnumerable<GtfsCalendarDate> ParseCalendarDates(Stream stream)
    {
        foreach (var row in GtfsCsvReader.ReadRows(stream))
        {
            if (!row.TryGetValue("service_id", out var id) ||
                !row.TryGetValue("date", out var dateRaw) ||
                string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            var date = ParseGtfsDate(dateRaw);
            var exceptionType = ParseInt(row, "exception_type");
            if (date is null || exceptionType is null)
            {
                continue;
            }

            yield return new GtfsCalendarDate(id.Trim(), date.Value, exceptionType.Value);
        }
    }

    private static GtfsFeedInfo? ParseFeedInfo(Stream stream)
    {
        GtfsFeedInfo? info = null;
        foreach (var row in GtfsCsvReader.ReadRows(stream))
        {
            info = new GtfsFeedInfo(
                ParseGtfsDate(row.GetValueOrDefault("feed_start_date")),
                ParseGtfsDate(row.GetValueOrDefault("feed_end_date")),
                NullIfEmpty(row, "feed_version"),
                NullIfEmpty(row, "feed_publisher_name"));
            break;
        }

        return info;
    }

    private static string? NullIfEmpty(IReadOnlyDictionary<string, string> row, string key) =>
        row.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : null;

    private static double? ParseDouble(IReadOnlyDictionary<string, string> row, string key)
    {
        if (!row.TryGetValue(key, out var raw) ||
            !double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return null;
        }

        return value;
    }

    private static int? ParseInt(IReadOnlyDictionary<string, string> row, string key)
    {
        if (!row.TryGetValue(key, out var raw) ||
            !int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            return null;
        }

        return value;
    }

    private static bool IsOne(IReadOnlyDictionary<string, string> row, string key) =>
        row.TryGetValue(key, out var raw) && raw.Trim() == "1";

    /// <summary>GTFS datum ve tvaru <c>YYYYMMDD</c>.</summary>
    public static DateOnly? ParseGtfsDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length != 8)
        {
            return null;
        }

        return int.TryParse(value.AsSpan(0, 4), out var year) &&
               int.TryParse(value.AsSpan(4, 2), out var month) &&
               int.TryParse(value.AsSpan(6, 2), out var day) &&
               year >= 1990 && year <= 2100 && month >= 1 && month <= 12 && day >= 1 && day <= 31
            ? new DateOnly(year, month, day)
            : null;
    }
}
