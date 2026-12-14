using System.Diagnostics;
using Fourway.Core.Models;
using Fourway.Core.Services.RaptorJourneySearch;
using Fourway.Core.Services.RaptorJourneySearch.Algorithm;
using Fourway.Core.Services.RaptorJourneySearch.Mapping;

namespace Fourway.Core.Services;

public sealed class RaptorJourneySearchService : IJourneySearchService
{
    private const int SecondsPerDay = 86400;
    private const int MaxLoggedSkips = 10;
    private const int MaxResults = 50;

    private readonly IRaptorDataSource _dataSource;
    private readonly RaptorServiceOptions _options;
    private readonly Dictionary<DateOnly, RaptorDayData> _days =[];
    private readonly SemaphoreSlim _daysLock = new(1, 1);

    public RaptorJourneySearchService(
        IRaptorDataSource dataSource,
        RaptorServiceOptions? options = null)
    {
        _dataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
        _options = options ?? new RaptorServiceOptions();
    }

    public void Invalidate()
    {
        lock (_days)
        {
            _days.Clear();
        }
    }

    public Task<IReadOnlyCollection<Journey>> SearchAsync(
        Stop fromStop,
        Stop toStop,
        DateTime departureTime,
        int limit,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(fromStop);

        ArgumentNullException.ThrowIfNull(toStop);

        if (fromStop.Id == toStop.Id)
            return Task.FromResult<IReadOnlyCollection<Journey>>(new List<Journey>());

        List<Stop> fromStops = new() { fromStop };
        List<Stop> toStops = new() { toStop };

        return SearchAsync(fromStops, toStops, departureTime, limit, ct);
    }

    public async Task<IReadOnlyCollection<Journey>> SearchAsync(
        IReadOnlyCollection<Stop> fromStops,
        IReadOnlyCollection<Stop> toStops,
        DateTime departureTime,
        int limit,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(fromStops);

        ArgumentNullException.ThrowIfNull(toStops);

        if (limit <= 0 || fromStops.Count == 0 || toStops.Count == 0)
            return new List<Journey>();

        if (limit > MaxResults)
            limit = MaxResults;

        DateOnly day = DateOnly.FromDateTime(departureTime);
        RaptorDayData data = await GetDayAsync(day, ct);

        int[] fromIndexes = Resolve(fromStops, data);
        int[] toIndexes = Resolve(toStops, data);

        if (fromIndexes.Length == 0 || toIndexes.Length == 0)
            return new List<Journey>();

        DateTime midnight = day.ToDateTime(TimeOnly.MinValue);
        int departureSeconds = (int)(departureTime - midnight).TotalSeconds;

        ct.ThrowIfCancellationRequested();

        IReadOnlyList<RaptorJourney> found =
            data.Raptor.SearchNext(fromIndexes, toIndexes, departureSeconds, limit);

        List<Journey> result = [];

        foreach (RaptorJourney journey in found)
        {
            Journey? mapped = data.Mapper.Map(journey, day);

            if (mapped != null)
                result.Add(mapped);
        }

        return result;
    }

    private static int[] Resolve(IEnumerable<Stop> stops, RaptorDayData data)
    {
        List<int> indexes = [];

        foreach (Stop stop in stops)
        {
            int index;

            if (data.StopIndex.TryGetValue(stop.Id, out index) && !indexes.Contains(index))
                indexes.Add(index);
        }

        return indexes.ToArray();
    }

    private async Task<RaptorDayData> GetDayAsync(DateOnly day, CancellationToken ct)
    {
        lock (_days)
        {
            RaptorDayData? cached;

            if (_days.TryGetValue(day, out cached))
                return cached;
        }

        await _daysLock.WaitAsync(ct);

        try
        {
            lock (_days)
            {
                RaptorDayData? cached;

                if (_days.TryGetValue(day, out cached))
                    return cached;
            }

            RaptorDayData built = await BuildDayAsync(day);

            lock (_days)
            {
                RemoveOldDays(day);
                _days[day] = built;
            }

            return built;
        }
        finally
        {
            _daysLock.Release();
        }
    }

    private void RemoveOldDays(DateOnly keep)
    {
        while (_days.Count >= _options.MaxCachedDays)
        {
            DateOnly? victim = null;
            int farthest = -1;

            foreach (KeyValuePair<DateOnly, RaptorDayData> pair in _days)
            {
                if (pair.Key == keep)
                    continue;

                int distance = Math.Abs(pair.Key.DayNumber - keep.DayNumber);

                if (distance > farthest)
                {
                    farthest = distance;
                    victim = pair.Key;
                }
            }

            if (victim == null)
                return;

            _days.Remove(victim.Value);
        }
    }

    private async Task<RaptorDayData> BuildDayAsync(DateOnly day)
    {
        // CancellationToken.None záměrně: sestavení dne je sdílené více volajícími,
        // takže zrušení jednoho requestu nesmí shodit ostatní.
        IReadOnlyList<Stop> stops = await _dataSource.GetStopsAsync(CancellationToken.None);

        Dictionary<Guid, int> stopIndex = [];

        for (int i = 0; i < stops.Count; i++)
            stopIndex[stops[i].Id] = i;

        TimetableBuilder builder = new(stops.Count);

        IReadOnlyList<StopTransfer> transfers =
            await _dataSource.GetTransfersAsync(CancellationToken.None);

        foreach (StopTransfer transfer in transfers)
        {
            int fromIndex;
            int toIndex;

            if (transfer.Seconds >= 0 &&
                stopIndex.TryGetValue(transfer.FromStopId, out fromIndex) &&
                stopIndex.TryGetValue(transfer.ToStopId, out toIndex))
            {
                builder.AddFootpath(fromIndex, toIndex, transfer.Seconds);
            }
        }

        List<TripSchedule> trips = [];
        List<string> skipped = [];

        await AddTripsForDate(day, 0, builder, stopIndex, trips, skipped);
        await AddTripsForDate(day.AddDays(-1), -SecondsPerDay, builder, stopIndex, trips, skipped);
        await AddTripsForDate(day.AddDays(1), SecondsPerDay, builder, stopIndex, trips, skipped);

        if (skipped.Count > 0)
        {
            Trace.TraceWarning("RAPTOR " + day + ": přeskočeno " + skipped.Count + " spojů.");

            for (int i = 0; i < skipped.Count && i < MaxLoggedSkips; i++)
                Trace.TraceWarning(skipped[i]);
        }

        Raptor raptor = new(builder.Build(), _options.Raptor);
        JourneyMapper mapper = new(new RaptorDayLookup(stops, trips));

        return new RaptorDayData(raptor, mapper, stopIndex);
    }

    private async Task AddTripsForDate(
        DateOnly date,
        int shift,
        TimetableBuilder builder,
        Dictionary<Guid, int> stopIndex,
        List<TripSchedule> trips,
        List<string> skipped)
    {
        IReadOnlyList<TripSchedule> schedules =
            await _dataSource.GetTripsAsync(date, CancellationToken.None);

        foreach (TripSchedule trip in schedules)
            TryAddTrip(trip, shift, builder, stopIndex, trips, skipped);
    }

    private void TryAddTrip(
        TripSchedule trip,
        int shift,
        TimetableBuilder builder,
        Dictionary<Guid, int> stopIndex,
        List<TripSchedule> trips,
        List<string> skipped)
    {
        int stopCount = trip.StopTimes.Count;

        if (stopCount < 2 ||
            trip.ArrivalSeconds.Length != stopCount ||
            trip.DepartureSeconds.Length != stopCount)
        {
            skipped.Add("Spoj přeskočen (špatný počet zastávek nebo časů): " + trip.Trip);
            return;
        }

        // Spoj z předchozího dne má smysl jen tehdy, když zasahuje do dnešního dne.
        if (trip.ArrivalSeconds[stopCount - 1] + shift < 0)
            return;

        // Ze zítřka bereme jen ranní okno.
        if (shift > 0 &&
            trip.DepartureSeconds[0] + shift > SecondsPerDay + _options.NextDayLookaheadSeconds)
        {
            return;
        }

        int[] indexes = new int[stopCount];

        for (int i = 0; i < stopCount; i++)
        {
            int index;

            if (stopIndex.TryGetValue(trip.StopTimes[i].StopId, out index))
            {
                indexes[i] = index;
                continue;
            }

            skipped.Add("Spoj přeskočen (neznámá zastávka na pozici " + i + "): " + trip.Trip);
            return;
        }

        try
        {
            builder.AddTrip(
                trips.Count,
                indexes,
                Shift(trip.ArrivalSeconds, shift),
                Shift(trip.DepartureSeconds, shift),
                trip.CanBoard,
                trip.CanAlight);

            // Index v seznamu trips musí odpovídat ID spoje v RAPTORu.
            trips.Add(trip);
        }
        catch (ArgumentException ex)
        {
            skipped.Add("Spoj přeskočen (" + ex.Message + "): " + trip.Trip);
        }
    }

    private static int[] Shift(int[] values, int shift)
    {
        if (shift == 0)
            return values;

        int[] result = new int[values.Length];

        for (int i = 0; i < values.Length; i++)
            result[i] = values[i] + shift;

        return result;
    }
}
