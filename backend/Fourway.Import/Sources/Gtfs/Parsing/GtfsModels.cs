namespace Fourway.Import.Sources.Gtfs.Parsing;

/// <summary>Řádek <c>agency.txt</c>.</summary>
public sealed record GtfsAgency(
    string AgencyId,
    string Name,
    string? Url,
    string? Phone,
    string? Email);

/// <summary>Řádek <c>routes.txt</c>.</summary>
public sealed record GtfsRoute(
    string RouteId,
    string AgencyId,
    string? ShortName,
    string? LongName,
    int RouteType);

/// <summary>Řádek <c>stops.txt</c>.</summary>
public sealed record GtfsStop(
    string StopId,
    string Name,
    double? Latitude,
    double? Longitude,
    string? ZoneId,
    int? LocationType,
    string? ParentStation,
    int? WheelchairBoarding);

/// <summary>Řádek <c>stop_times.txt</c>.</summary>
public sealed record GtfsStopTime(
    string TripId,
    string? ArrivalTime,
    string? DepartureTime,
    string StopId,
    int StopSequence);

/// <summary>Řádek <c>trips.txt</c>.</summary>
public sealed record GtfsTrip(
    string RouteId,
    string ServiceId,
    string TripId,
    int? DirectionId,
    int? WheelchairAccessible,
    int? BikesAllowed);

/// <summary>Řádek <c>calendar.txt</c>.</summary>
public sealed record GtfsCalendar(
    string ServiceId,
    bool Monday,
    bool Tuesday,
    bool Wednesday,
    bool Thursday,
    bool Friday,
    bool Saturday,
    bool Sunday,
    DateOnly StartDate,
    DateOnly EndDate);

/// <summary>Řádek <c>calendar_dates.txt</c>.</summary>
public sealed record GtfsCalendarDate(
    string ServiceId,
    DateOnly Date,
    int ExceptionType);

/// <summary>Řádek <c>feed_info.txt</c>.</summary>
public sealed record GtfsFeedInfo(
    DateOnly? StartDate,
    DateOnly? EndDate,
    string? Version,
    string? PublisherName);

/// <summary>Kompletní statický GTFS feed v paměti.</summary>
public sealed class GtfsFeed
{
    public required string ArchiveName { get; init; }
    public required string FileHash { get; init; }

    public List<GtfsAgency> Agencies { get; } = [];
    public List<GtfsRoute> Routes { get; } = [];
    public List<GtfsStop> Stops { get; } = [];
    public List<GtfsStopTime> StopTimes { get; } = [];
    public List<GtfsTrip> Trips { get; } = [];
    public List<GtfsCalendar> Calendars { get; } = [];
    public List<GtfsCalendarDate> CalendarDates { get; } = [];
    public GtfsFeedInfo? FeedInfo { get; set; }
}
