using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Fourway.Core.Models;
using Fourway.Import.Normalization;
using Fourway.Import.Sources.Gtfs.Parsing;

namespace Fourway.Import.Sources.Gtfs.Normalization;

/// <summary>
/// Normalizuje statický GTFS feed do sady <see cref="NormalizedImportPackage"/> —
/// jeden balíček na každou linku (<c>route_id</c>).
/// </summary>
/// <remarks>
/// GTFS neobsahuje "trasu linky" jako samostatnou entitu — stop sequence je
/// definována na úrovni spojů. Zastávky trasy se proto odvodí jako seřazená
/// kvantitativní unie všech zastávek jejích spojů (pozice se normalizuje
/// v rámci délky spoje a u opačného směru (<c>direction_id = 1</c>) se
/// převrátí, aby se směry daly sloučit do jednoho pořadí).
/// </remarks>
public sealed class GtfsFeedNormalizer
{
    /// <summary>Kód IDS systému pro veřejná čísla GTFS linek.</summary>
    public const string IdsSystemCode = "GTFS";

    private const string SourceName = "GTFS";

    /// <summary>
    /// Převede feed na balíčky. <paramref name="feedHash"/> je hash celého
    /// archivu; pro každý balíček se počítá jeho kombinace s route_id,
    /// aby šlo balíčky deduplikovat jednotlivě.
    /// </summary>
    public IReadOnlyList<NormalizedImportPackage> Normalize(
        GtfsFeed feed,
        string archiveFileName,
        string feedHash)
    {
        var agenciesById = feed.Agencies
            .GroupBy(a => a.AgencyId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var stopTimesByTrip = feed.StopTimes
            .GroupBy(st => st.TripId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<GtfsStopTime>)g.ToList(), StringComparer.Ordinal);

        var stopsById = feed.Stops
            .GroupBy(s => s.StopId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var calendarsById = feed.Calendars
            .GroupBy(c => c.ServiceId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var calendarDatesByService = feed.CalendarDates
            .GroupBy(d => d.ServiceId, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<GtfsCalendarDate>)g.ToList(),
                StringComparer.Ordinal);

        var feedStart = feed.FeedInfo?.StartDate
            ?? feed.Calendars.Select(c => c.StartDate).DefaultIfEmpty().Min();
        var feedEnd = feed.FeedInfo?.EndDate
            ?? feed.Calendars.Select(c => c.EndDate).DefaultIfEmpty().Max();
        if (feedStart == default)
        {
            feedStart = DateOnly.FromDateTime(DateTime.UnixEpoch);
        }
        if (feedEnd == default || feedEnd < feedStart)
        {
            feedEnd = feedStart;
        }

        var packages = new List<NormalizedImportPackage>(feed.Routes.Count);
        var usedRouteIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var route in feed.Routes)
        {
            if (!usedRouteIds.Add(route.RouteId))
            {
                continue;
            }

            packages.Add(NormalizeRoute(
                feed,
                route,
                agenciesById,
                stopTimesByTrip,
                stopsById,
                calendarsById,
                calendarDatesByService,
                feedStart,
                feedEnd,
                archiveFileName,
                feedHash));
        }

        return packages;
    }

    private NormalizedImportPackage NormalizeRoute(
        GtfsFeed feed,
        GtfsRoute route,
        IReadOnlyDictionary<string, GtfsAgency> agenciesById,
        IReadOnlyDictionary<string, IReadOnlyList<GtfsStopTime>> stopTimesByTrip,
        IReadOnlyDictionary<string, GtfsStop> stopsById,
        IReadOnlyDictionary<string, GtfsCalendar> calendarsById,
        IReadOnlyDictionary<string, IReadOnlyList<GtfsCalendarDate>> calendarDatesByService,
        DateOnly feedStart,
        DateOnly feedEnd,
        string archiveFileName,
        string feedHash)
    {
        var trips = feed.Trips
            .Where(t => string.Equals(t.RouteId, route.RouteId, StringComparison.Ordinal))
            .OrderBy(t => t.TripId, StringComparer.Ordinal)
            .ToList();
        if (trips.Count == 0)
        {
            throw new InvalidDataException(
                $"GTFS linka '{route.RouteId}' nemá žádné spoje.");
        }

        // --- Logické zastávky: seskupení nástupištních bodů ---
        var logicalStops = BuildLogicalStops(trips, stopTimesByTrip, stopsById);

        // --- Pořadí zastávek trasy ---
        var (routeStopSequenceByLogical, routeStops) = BuildRouteStops(logicalStops, trips, stopTimesByTrip);

        // --- Spoje a časy zastavení ---
        var normalizedTrips = new List<NormalizedTrip>(trips.Count);
        var usedTripNumbers = new HashSet<int>();
        var fallbackTripNumber = 0;
        var sourceStopTimeCount = 0;

        foreach (var trip in trips)
        {
            if (!stopTimesByTrip.TryGetValue(trip.TripId, out var stopTimes) || stopTimes.Count == 0)
            {
                continue;
            }

            var orderedStopTimes = stopTimes
                .OrderBy(st => st.StopSequence)
                .ToList();
            sourceStopTimeCount += orderedStopTimes.Count;

            var service = BuildService(
                trip.ServiceId,
                calendarsById,
                calendarDatesByService,
                feedStart,
                feedEnd);

            var normalizedStopTimes = new List<NormalizedStopTime>(orderedStopTimes.Count);
            foreach (var stopTime in orderedStopTimes)
            {
                if (!logicalStops.BySourceStopId.TryGetValue(stopTime.StopId, out var logicalIndex) ||
                    !routeStopSequenceByLogical.TryGetValue(logicalIndex, out var routeStopSequence))
                {
                    continue;
                }

                normalizedStopTimes.Add(new NormalizedStopTime(
                    routeStopSequence,
                    PlatformCode: null,
                    ParseGtfsTime(stopTime.ArrivalTime),
                    ParseGtfsTime(stopTime.DepartureTime),
                    ArrivalTimeMax: null,
                    DepartureTimeMax: null,
                    StopKind.Stops,
                    RequestStop: false,
                    BoardFront: false,
                    TariffKm: null,
                    ActualKm: null));
            }

            if (normalizedStopTimes.Count == 0)
            {
                continue;
            }

            var tripNumber = ParseTripNumber(trip.TripId);
            if (tripNumber is null || !usedTripNumbers.Add(tripNumber.Value))
            {
                do
                {
                    fallbackTripNumber++;
                } while (!usedTripNumbers.Add(fallbackTripNumber));
                tripNumber = fallbackTripNumber;
            }

            normalizedTrips.Add(new NormalizedTrip(
                tripNumber.Value,
                service,
                new NormalizedTripFeatures(
                    WheelchairAccessible: trip.WheelchairAccessible == 1,
                    BikesAllowed: trip.BikesAllowed == 1,
                    LocalTransportExcluded: false),
                SkippedPassThroughStopTimes: 0,
                normalizedStopTimes,
                ExternalId: $"gtfs:{trip.TripId}"));
        }

        if (normalizedTrips.Count == 0)
        {
            throw new InvalidDataException(
                $"GTFS linka '{route.RouteId}' nemá žádné spoje se zastávkami.");
        }

        // --- Dopravce ---
        var agency = agenciesById.GetValueOrDefault(route.AgencyId)
            ?? feed.Agencies.FirstOrDefault()
            ?? throw new InvalidDataException(
                $"GTFS linka '{route.RouteId}' odkazuje na neznámého dopravce '{route.AgencyId}'.");
        var branchNumber = ParseBranchNumber(agency.AgencyId);

        var agencies = new List<NormalizedAgency>
        {
            new(
                branchNumber,
                Ico: null,
                Dic: null,
                agency.Name,
                AgencyLegalForm.LegalPerson,
                PersonName: null,
                Address: null,
                PhonePrefix: null,
                Phone1: agency.Phone,
                Phone2: null,
                Fax: null,
                agency.Email,
                agency.Url)
        };

        var (lineType, vehicleMode) = MapRouteType(route.RouteType);
        var shortName = string.IsNullOrWhiteSpace(route.ShortName) ? route.RouteId : route.ShortName.Trim();
        var publicNumber = shortName.Length <= Route.PublicNumberMaxLength
            ? shortName
            : shortName[..Route.PublicNumberMaxLength];

        var normalizedRoute = new NormalizedRoute(
            LicenseNumber: route.RouteId.Length <= Route.LicenseNumberMaxLength
                ? route.RouteId
                : route.RouteId[..Route.LicenseNumberMaxLength],
            Variant: 1,
            ValidFrom: feedStart,
            ValidTo: feedEnd,
            Name: string.IsNullOrWhiteSpace(route.LongName)
                ? shortName
                : route.LongName.Trim(),
            LineType: lineType,
            VehicleMode: vehicleMode,
            OneWay: false,
            LicenseRef: null,
            LicenseValidFrom: null,
            LicenseValidTo: null,
            ApprovingAuthority: null,
            AgencyIco: null,
            AgencyBranchNumber: branchNumber,
            GtfsRouteType: (short)route.RouteType,
            PublicNumber: publicNumber);

        var routeIdsInfo = new[]
        {
            new NormalizedRouteIdsInfo(IdsSystemCode, publicNumber, FullyIntegrated: true)
        };

        var packageHash = ComputePackageHash(feedHash, route.RouteId);

        return new NormalizedImportPackage(
            SourceName,
            $"{archiveFileName}:{route.RouteId}",
            packageHash,
            SourceVersion: feed.FeedInfo?.Version is { Length: >= 8 } version
                ? version[..8]
                : feedStart.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
            ExportedOn: ParseFeedVersionDate(feed.FeedInfo?.Version) ?? feedEnd,
            agencies,
            normalizedRoute,
            logicalStops.Stops,
            routeStops,
            normalizedTrips,
            routeIdsInfo,
            sourceStopTimeCount,
            AllowPublicRouteMatch: true);
    }

    private sealed record LogicalStopGroup(
        int Index,
        string Name,
        double? Latitude,
        double? Longitude,
        string? ZoneId,
        bool WheelchairAccessible,
        IReadOnlyList<string> MemberStopIds);

    private sealed class LogicalStops
    {
        public required List<NormalizedSourceStop> Stops { get; init; }
        public required Dictionary<string, int> BySourceStopId { get; init; }
        public required List<LogicalStopGroup> Groups { get; init; }
    }

    /// <summary>
    /// Seskupí GTFS zastávky do logických celků: nástupištní body se stejným
    /// <c>parent_station</c> tvoří jednu zastávku, osiřelé body se seskupí
    /// podle normalizovaného názvu (shodné názvy se v DB stejně deduplikují).
    /// </summary>
    private static LogicalStops BuildLogicalStops(
        IReadOnlyList<GtfsTrip> trips,
        IReadOnlyDictionary<string, IReadOnlyList<GtfsStopTime>> stopTimesByTrip,
        IReadOnlyDictionary<string, GtfsStop> stopsById)
    {
        var usedStopIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var trip in trips)
        {
            if (stopTimesByTrip.TryGetValue(trip.TripId, out var stopTimes))
            {
                foreach (var st in stopTimes)
                {
                    usedStopIds.Add(st.StopId);
                }
            }
        }

        var groups = new List<LogicalStopGroup>();
        var groupIndexByKey = new Dictionary<string, int>(StringComparer.Ordinal);
        var bySourceStopId = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var stopId in usedStopIds.OrderBy(x => x, StringComparer.Ordinal))
        {
            if (!stopsById.TryGetValue(stopId, out var stop))
            {
                continue;
            }

            var key = !string.IsNullOrWhiteSpace(stop.ParentStation)
                ? $"parent:{stop.ParentStation.Trim()}"
                : $"name:{NormalizeGroupKey(stop.Name)}";

            if (!groupIndexByKey.TryGetValue(key, out var groupIndex))
            {
                groupIndex = groups.Count;
                groupIndexByKey[key] = groupIndex;
                groups.Add(new LogicalStopGroup(
                    groupIndex,
                    stop.Name,
                    stop.Latitude,
                    stop.Longitude,
                    stop.ZoneId,
                    WheelchairAccessible: stop.WheelchairBoarding == 1,
                    MemberStopIds: []));
            }

            var group = groups[groupIndex];
            var memberIds = group.MemberStopIds.ToList();
            memberIds.Add(stopId);
            if (!string.IsNullOrWhiteSpace(stop.ParentStation))
            {
                memberIds.Add(stop.ParentStation.Trim());
            }

            groups[groupIndex] = group with
            {
                WheelchairAccessible = group.WheelchairAccessible || stop.WheelchairBoarding == 1,
                MemberStopIds = memberIds,
                // První dostupná pozice jako reprezentant skupiny.
                Latitude = group.Latitude ?? stop.Latitude,
                Longitude = group.Longitude ?? stop.Longitude
            };
            bySourceStopId[stopId] = groupIndex;
        }

        var stops = groups
            .Select(g =>
            {
                var parsed = StopNameParser.ParseHradecKralove(g.Name);
                return new NormalizedSourceStop(
                    g.Index + 1,
                    new NormalizedStop(
                        parsed.Municipality,
                        parsed.MunicipalityPart,
                        parsed.LocalityDetail,
                        StopNameParser.HradecDistrictCode,
                        "CZ",
                        HasPlatform: false,
                        WheelchairAccessible: g.WheelchairAccessible,
                        HasShelter: false,
                        HasInfoBoard: false,
                        HasLighting: false,
                        g.Latitude,
                        g.Longitude,
                        "GTFS"),
                    g.MemberStopIds.Distinct(StringComparer.Ordinal).ToArray());
            })
            .ToList();

        return new LogicalStops
        {
            Stops = stops,
            BySourceStopId = bySourceStopId,
            Groups = groups
        };
    }

    private static string NormalizeGroupKey(string name)
    {
        var decomposed = name.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (char.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(c));
            }
        }

        return builder.ToString().Trim();
    }

    /// <summary>
    /// Vypočítá pořadí zastávek trasy: pro každou logickou zastávku průměrnou
    /// normalizovanou pozici přes všechny spoje (u direction_id = 1 obrácenou).
    /// </summary>
    private static (Dictionary<int, int> SequenceByGroup, List<NormalizedRouteStop> RouteStops) BuildRouteStops(
        LogicalStops logicalStops,
        IReadOnlyList<GtfsTrip> trips,
        IReadOnlyDictionary<string, IReadOnlyList<GtfsStopTime>> stopTimesByTrip)
    {
        var positionSum = new Dictionary<int, double>();
        var positionCount = new Dictionary<int, int>();

        foreach (var trip in trips)
        {
            if (!stopTimesByTrip.TryGetValue(trip.TripId, out var stopTimes) || stopTimes.Count == 0)
            {
                continue;
            }

            var ordered = stopTimes.OrderBy(st => st.StopSequence).ToList();
            var flip = trip.DirectionId == 1;
            var lastIndex = ordered.Count - 1;

            for (var i = 0; i < ordered.Count; i++)
            {
                if (!logicalStops.BySourceStopId.TryGetValue(ordered[i].StopId, out var groupIndex))
                {
                    continue;
                }

                double position;
                if (lastIndex <= 0)
                {
                    position = 0.5;
                }
                else
                {
                    var normalized = (double)i / lastIndex;
                    position = flip ? 1.0 - normalized : normalized;
                }

                positionSum[groupIndex] = positionSum.GetValueOrDefault(groupIndex) + position;
                positionCount[groupIndex] = positionCount.GetValueOrDefault(groupIndex) + 1;
            }
        }

        var orderedGroups = logicalStops.Groups
            .OrderBy(g => positionCount.GetValueOrDefault(g.Index) > 0
                ? positionSum[g.Index] / positionCount[g.Index]
                : double.MaxValue)
            .ThenBy(g => g.Index)
            .ToList();

        var sequenceByGroup = new Dictionary<int, int>();
        var routeStops = new List<NormalizedRouteStop>(orderedGroups.Count);
        var sequence = 0;
        foreach (var group in orderedGroups)
        {
            sequence++;
            sequenceByGroup[group.Index] = sequence;
            routeStops.Add(new NormalizedRouteStop(
                sequence,
                group.Index + 1,
                group.ZoneId is { Length: > 0 } zone
                    ? new[] { zone }
                    : Array.Empty<string>(),
                RequestStop: false));
        }

        return (sequenceByGroup, routeStops);
    }

    /// <summary>
    /// Sestaví <see cref="Service"/> z GTFS calendar + calendar_dates.
    /// </summary>
    private static Service BuildService(
        string serviceId,
        IReadOnlyDictionary<string, GtfsCalendar> calendarsById,
        IReadOnlyDictionary<string, IReadOnlyList<GtfsCalendarDate>> calendarDatesByService,
        DateOnly feedStart,
        DateOnly feedEnd)
    {
        var service = new Service();
        var patternAdded = false;

        if (calendarsById.TryGetValue(serviceId, out var calendar))
        {
            if (calendar.Monday || calendar.Tuesday || calendar.Wednesday || calendar.Thursday ||
                calendar.Friday || calendar.Saturday || calendar.Sunday)
            {
                service.AddPattern(
                    calendar.Monday, calendar.Tuesday, calendar.Wednesday, calendar.Thursday,
                    calendar.Friday, calendar.Saturday, calendar.Sunday,
                    calendar.StartDate, calendar.EndDate);
                patternAdded = true;
            }
        }

        if (!patternAdded)
        {
            // Služba definovaná pouze přes calendar_dates — založíme ji
            // na celý period feedu; konkrétní dny řeší výjimky.
            service.AddPattern(true, true, true, true, true, true, true, feedStart, feedEnd);
        }

        if (calendarDatesByService.TryGetValue(serviceId, out var dates))
        {
            foreach (var date in dates.OrderBy(d => d.Date))
            {
                var type = date.ExceptionType == 1
                    ? ServiceExceptionType.Runs
                    : date.ExceptionType == 2
                        ? ServiceExceptionType.DoesNotRun
                        : (ServiceExceptionType?)null;
                if (type is null)
                {
                    continue;
                }

                if (service.Exceptions.All(x => x.Date != date.Date))
                {
                    service.AddException(date.Date, type.Value);
                }
            }
        }

        service.RecomputeRuleHash();
        return service;
    }

    /// <summary>
    /// Číslo spoje: GTFS <c>trip_id</c> není číselné, ale v tomto feedu
    /// má tvar <c>&lt;route&gt;_&lt;…&gt;_&lt;číslo&gt;</c> — bereme poslední
    /// číselný segment. Jinak <see langword="null"/>.
    /// </summary>
    private static int? ParseTripNumber(string tripId)
    {
        var lastUnderscore = tripId.LastIndexOf('_');
        var candidate = lastUnderscore >= 0 ? tripId[(lastUnderscore + 1)..] : tripId;
        return int.TryParse(candidate, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) &&
               value > 0
            ? value
            : null;
    }

    private static TimeSpan? ParseGtfsTime(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var parts = raw.Trim().Split(':');
        if (parts.Length < 2 ||
            !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var hours) ||
            !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes))
        {
            return null;
        }

        var seconds = 0;
        if (parts.Length > 2)
        {
            if (int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var sec))
            {
                seconds = sec;
            }
            else if (double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var secDouble))
            {
                seconds = (int)Math.Round(secDouble);
            }
            else
            {
                return null;
            }
        }

        if (hours < 0 || minutes is < 0 or > 59 || seconds is < 0 or > 59)
        {
            return null;
        }

        return new TimeSpan(hours, minutes, seconds);
    }

    private static (RouteLineType LineType, VehicleMode VehicleMode) MapRouteType(int routeType) =>
        routeType switch
        {
            0 => (RouteLineType.Urban, VehicleMode.Tram),          // tramvaj / linka lehké dráhy
            1 => (RouteLineType.Urban, VehicleMode.Tram),          // metro
            2 => (RouteLineType.Regional, VehicleMode.Train),      // železnice
            3 => (RouteLineType.Urban, VehicleMode.Bus),           // autobus
            4 => (RouteLineType.LongDistance, VehicleMode.Ferry),  // trajekt
            5 => (RouteLineType.Urban, VehicleMode.CableCar),     // lanovka
            6 => (RouteLineType.Urban, VehicleMode.CableCar),     // lanová dráha
            7 => (RouteLineType.Urban, VehicleMode.CableCar),     // visutá dráha
            11 => (RouteLineType.Urban, VehicleMode.Trolleybus),  // trolejbus
            12 => (RouteLineType.Urban, VehicleMode.Tram),        // monorail
            _ => throw new InvalidDataException($"Nepodporovaný GTFS route_type '{routeType}'.")
        };

    private static int ParseBranchNumber(string agencyId) =>
        int.TryParse(agencyId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value
            : 1;

    private static DateOnly? ParseFeedVersionDate(string? version)
    {
        // feed_version má typicky tvar YYYYMMDDHHMMSS.
        if (version is { Length: >= 8 } &&
            GtfsFeedParser.ParseGtfsDate(version[..8]) is { } date)
        {
            return date;
        }

        return null;
    }

    private static string ComputePackageHash(string feedHash, string routeId)
    {
        var bytes = SHA256.HashData(
            Encoding.UTF8.GetBytes($"{feedHash}|{routeId}"));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
