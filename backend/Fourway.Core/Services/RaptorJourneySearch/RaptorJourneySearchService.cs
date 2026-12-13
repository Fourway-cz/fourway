using System.Diagnostics;
using Fourway.Core.Models;

namespace Fourway.Core.Services;

public sealed class RaptorJourneySearchService : IJourneySearchService
{
    private const int SecondsPerDay = 86400;
    private const int MaxLoggedSkips = 10;
    private const int MaxResults = 50;

    private readonly IRaptorDataSource _dataSource;
    private readonly RaptorServiceOptions _options;
    private readonly Dictionary<DateOnly, RaptorDayData> _days =
        new Dictionary<DateOnly, RaptorDayData>();
    private readonly SemaphoreSlim _daysLock = new SemaphoreSlim(1, 1);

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
        if (fromStop == null)
            throw new ArgumentNullException(nameof(fromStop));

        if (toStop == null)
            throw new ArgumentNullException(nameof(toStop));

        if (fromStop.Id == toStop.Id)
            return Task.FromResult<IReadOnlyCollection<Journey>>(new List<Journey>());

        List<Stop> fromStops = new List<Stop>();
        fromStops.Add(fromStop);

        List<Stop> toStops = new List<Stop>();
        toStops.Add(toStop);

        return SearchAsync(fromStops, toStops, departureTime, limit, ct);
    }

    public async Task<IReadOnlyCollection<Journey>> SearchAsync(
        IReadOnlyCollection<Stop> fromStops,
        IReadOnlyCollection<Stop> toStops,
        DateTime departureTime,
        int limit,
        CancellationToken ct = default)
    {
        if (fromStops == null)
            throw new ArgumentNullException(nameof(fromStops));

        if (toStops == null)
            throw new ArgumentNullException(nameof(toStops));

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

        List<Journey> result = new List<Journey>();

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
        List<int> indexes = new List<int>();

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

        Dictionary<Guid, int> stopIndex = new Dictionary<Guid, int>();

        for (int i = 0; i < stops.Count; i++)
            stopIndex[stops[i].Id] = i;

        TimetableBuilder builder = new TimetableBuilder(stops.Count);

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

        List<TripSchedule> trips = new List<TripSchedule>();
        List<string> skipped = new List<string>();

        await AddTripsForDate(day, 0, builder, stopIndex, trips, skipped);
        await AddTripsForDate(day.AddDays(-1), -SecondsPerDay, builder, stopIndex, trips, skipped);
        await AddTripsForDate(day.AddDays(1), SecondsPerDay, builder, stopIndex, trips, skipped);

        if (skipped.Count > 0)
        {
            Trace.TraceWarning("RAPTOR " + day + ": přeskočeno " + skipped.Count + " spojů.");

            for (int i = 0; i < skipped.Count && i < MaxLoggedSkips; i++)
                Trace.TraceWarning(skipped[i]);
        }

        Raptor raptor = new Raptor(builder.Build(), _options.Raptor);
        JourneyMapper mapper = new JourneyMapper(new RaptorDayLookup(stops, trips));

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
