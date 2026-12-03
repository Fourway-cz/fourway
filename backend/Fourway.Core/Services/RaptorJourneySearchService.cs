using System.Collections.Concurrent;
using System.Diagnostics;
using Fourway.Core.Models;
using Route = Fourway.Core.Models.Route;

namespace Fourway.Core.Services;

public sealed record TripSchedule(
    Trip Trip,
    Route Route,
    IReadOnlyList<RouteIdsInfo> IdsInfos,
    IReadOnlyList<StopTime> StopTimes,
    int[] ArrivalSeconds,
    int[] DepartureSeconds,
    bool[]? CanBoard = null,
    bool[]? CanAlight = null);

public interface IRaptorDataSource
{
    Task<IReadOnlyList<Stop>> GetStopsAsync(CancellationToken ct);
    Task<IReadOnlyList<TripSchedule>> GetTripsAsync(DateOnly serviceDate, CancellationToken ct);
}

public class RaptorJourneySearchService(IRaptorDataSource dataSource) : IJourneySearchService
{
    private const int SecondsPerDay = 86400;

    private readonly ConcurrentDictionary<DateOnly, Lazy<Task<DayData>>> _days = new();

    public async Task<IReadOnlyCollection<Journey>> SearchAsync(
        Stop fromStop,
        Stop toStop,
        DateTime departureTime,
        int limit,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(fromStop);
        ArgumentNullException.ThrowIfNull(toStop);

        if (limit <= 0)
            return [];

        DateOnly day = DateOnly.FromDateTime(departureTime);
        DayData data = await GetDayAsync(day, ct);

        if (!data.StopIndex.TryGetValue(fromStop.Id, out int fromIdx) ||
            !data.StopIndex.TryGetValue(toStop.Id, out int toIdx))
            return [];

        int depSeconds = (int)(departureTime - day.ToDateTime(TimeOnly.MinValue)).TotalSeconds;

        ct.ThrowIfCancellationRequested();

        IReadOnlyList<RaptorJourney> found = data.Raptor.SearchNext([fromIdx], [toIdx], depSeconds, limit);

        return found
            .Select(j => data.Mapper.Map(j, day))
            .OfType<Journey>()
            .ToList();
    }

    private async Task<DayData> GetDayAsync(DateOnly day, CancellationToken ct)
    {
        Lazy<Task<DayData>> lazy = _days.GetOrAdd(
            day,
            d => new Lazy<Task<DayData>>(() => BuildDayAsync(d)));

        try
        {
            return await lazy.Value.WaitAsync(ct);
        }
        catch
        {
            if (lazy is { IsValueCreated: true, Value.IsFaulted: true })
                _days.TryRemove(day, out _);

            throw;
        }
    }

    private sealed record DayData(
        Raptor Raptor,
        JourneyMapper Mapper,
        Dictionary<object, int> StopIndex);

    private sealed class DayLookup(
        IReadOnlyList<Stop> stops,
        IReadOnlyList<TripSchedule> trips) : IJourneyLookup
    {
        public Stop GetStop(int stopId) => stops[stopId];

        public Trip GetTrip(int tripId) => trips[tripId].Trip;

        public Route GetRoute(int tripId) => trips[tripId].Route;

        public IReadOnlyList<RouteIdsInfo> GetIdsInfos(int tripId)
            => trips[tripId].IdsInfos;

        public IReadOnlyList<StopTime> GetStopTimes(int tripId)
            => trips[tripId].StopTimes;
    }

    private async Task<DayData> BuildDayAsync(DateOnly day)
    {
        IReadOnlyList<Stop> stops = await dataSource.GetStopsAsync(CancellationToken.None);

        Dictionary<object, int> stopIndex = new Dictionary<object, int>(stops.Count);

        for (int i = 0; i < stops.Count; i++)
            stopIndex[stops[i].Id] = i;

        IReadOnlyList<TripSchedule> today = await dataSource.GetTripsAsync(day, CancellationToken.None);
        IReadOnlyList<TripSchedule> yesterday = await dataSource.GetTripsAsync(day.AddDays(-1), CancellationToken.None);

        TimetableBuilder builder = new TimetableBuilder(stops.Count);
        List<TripSchedule> trips = new List<TripSchedule>();

        foreach (TripSchedule t in today)
            TryAdd(t, 0);

        foreach (TripSchedule t in yesterday)
            TryAdd(t, -SecondsPerDay);

        Raptor raptor = new Raptor(builder.Build());
        JourneyMapper mapper = new JourneyMapper(new DayLookup(stops, trips));

        return new DayData(raptor, mapper, stopIndex);

        void TryAdd(TripSchedule t, int shift)
        {
            int n = t.StopTimes.Count;

            if (n < 2 ||
                t.ArrivalSeconds.Length != n ||
                t.DepartureSeconds.Length != n)
            {
                Trace.TraceWarning(
                    $"Spoj přeskočen (špatný počet zastávek nebo časů): {t.Trip}");

                return;
            }

            if (t.ArrivalSeconds[n - 1] + shift < 0)
                return;

            int[] idx = new int[n];

            for (int i = 0; i < n; i++)
            {
                if (stopIndex.TryGetValue(t.StopTimes[i].StopId, out idx[i])) continue;
                Trace.TraceWarning(
                    $"Spoj přeskočen (neznámá zastávka na pozici {i}): {t.Trip}");

                return;
            }
            
            try
            {
                builder.AddTrip(
                    trips.Count,
                    idx,
                    Shift(t.ArrivalSeconds, shift),
                    Shift(t.DepartureSeconds, shift),
                    t.CanBoard,
                    t.CanAlight);

                trips.Add(t);
            }
            catch (ArgumentException ex)
            {
                Trace.TraceWarning($"Spoj přeskočen ({ex.Message}): {t.Trip}");
            }
        }

        static int[] Shift(int[] values, int shift)
        {
            return shift == 0
                ? values
                : Array.ConvertAll(values, value => value + shift);
        }
    }

    public sealed class RaptorTrip
    {
        public required int Id { get; init; }
        public required int[] Arr { get; init; }
        public required int[] Dep { get; init; }
    }

    public sealed class RaptorRoute
    {
        public required int[] Stops { get; init; }
        public required bool[] CanBoard { get; init; }
        public required bool[] CanAlight { get; init; }
        public required RaptorTrip[] Trips { get; init; }
    }

    public readonly record struct Footpath(int To, int Seconds);

    public sealed class Timetable
    {
        public required int StopCount { get; init; }
        public required RaptorRoute[] Routes { get; init; }
        public required (int Route, int Pos)[][] RoutesAtStop { get; init; }
        public required Footpath[][] Footpaths { get; init; }
        public required int[] TransferSeconds { get; init; }
    }

    private sealed class TimetableBuilder
    {
        private sealed class Pattern
        {
            public required int[] Stops;
            public required bool[] Board;
            public required bool[] Alight;
            public readonly List<RaptorTrip> Trips = new();
        }

        private readonly int _stopCount;
        private readonly Dictionary<string, Pattern> _patterns = new();
        private readonly List<Footpath>[] _foot;
        private readonly int[] _transfer;

        public TimetableBuilder(int stopCount)
        {
            _stopCount = stopCount;
            _foot = new List<Footpath>[stopCount];

            for (int i = 0; i < stopCount; i++)
                _foot[i] = [];

            _transfer = new int[stopCount];
            Array.Fill(_transfer, -1);
        }

        public void AddTrip(
            int tripId,
            int[] stops,
            int[] arr,
            int[] dep,
            bool[]? canBoard = null,
            bool[]? canAlight = null)
        {
            int n = stops.Length;

            if (n < 2)
                throw new ArgumentException($"Spoj {tripId}: méně než 2 zastávky.");

            if (arr.Length != n || dep.Length != n)
                throw new ArgumentException($"Spoj {tripId}: délky polí nesedí.");

            if (canBoard is { } cb && cb.Length != n)
                throw new ArgumentException($"Spoj {tripId}: canBoard má špatnou délku.");

            if (canAlight is { } ca && ca.Length != n)
                throw new ArgumentException($"Spoj {tripId}: canAlight má špatnou délku.");

            for (int i = 0; i < n; i++)
            {
                if ((uint)stops[i] >= (uint)_stopCount)
                    throw new ArgumentException($"Spoj {tripId}: neplatná zastávka {stops[i]}.");

                if (arr[i] > dep[i])
                    throw new ArgumentException(
                        $"Spoj {tripId}: příjezd je po odjezdu na pozici {i}.");

                if (i > 0 && dep[i - 1] > arr[i])
                    throw new ArgumentException(
                        $"Spoj {tripId}: čas jde zpět na pozici {i}.");
            }

            bool[] board = canBoard ?? Enumerable.Repeat(true, n).ToArray();
            bool[] alight = canAlight ?? Enumerable.Repeat(true, n).ToArray();

            string key = $"{string.Join(',', stops)}|{Flags(board)}|{Flags(alight)}";

            if (!_patterns.TryGetValue(key, out var p))
            {
                _patterns[key] = p = new Pattern
                {
                    Stops = (int[])stops.Clone(),
                    Board = (bool[])board.Clone(),
                    Alight = (bool[])alight.Clone()
                };
            }

            p.Trips.Add(new RaptorTrip
            {
                Id = tripId,
                Arr = arr,
                Dep = dep
            });
        }

        public Timetable Build()
        {
            List<RaptorRoute> routes = new List<RaptorRoute>();
            List<(int, int)>[] at = new List<(int, int)>[_stopCount];

            for (int s = 0; s < _stopCount; s++)
                at[s] = [];

            foreach (Pattern p in _patterns.Values)
            {
                List<RaptorTrip> sorted = p.Trips
                    .OrderBy(t => t.Dep[0])
                    .ThenBy(t => t.Arr[^1])
                    .ToList();

                List<List<RaptorTrip>> buckets = new List<List<RaptorTrip>>();

                foreach (RaptorTrip t in sorted)
                {
                    List<RaptorTrip>? bucket = buckets.FirstOrDefault(b => !Overtakes(b[^1], t));

                    if (bucket == null)
                        buckets.Add(bucket = []);

                    bucket.Add(t);
                }

                foreach (List<RaptorTrip> b in buckets)
                {
                    int id = routes.Count;

                    routes.Add(new RaptorRoute
                    {
                        Stops = p.Stops,
                        CanBoard = p.Board,
                        CanAlight = p.Alight,
                        Trips = b.ToArray()
                    });

                    for (int i = 0; i < p.Stops.Length - 1; i++)
                    {
                        if (p.Board[i])
                            at[p.Stops[i]].Add((id, i));
                    }
                }
            }

            return new Timetable
            {
                StopCount = _stopCount,
                Routes = routes.ToArray(),
                RoutesAtStop = at.Select(l => l.ToArray()).ToArray(),
                Footpaths = _foot.Select(l => l.ToArray()).ToArray(),
                TransferSeconds = _transfer
            };
        }

        private static bool Overtakes(RaptorTrip prev, RaptorTrip next)
        {
            return prev.Dep.Where((t, i) => next.Dep[i] < t || next.Arr[i] < prev.Arr[i]).Any();
        }

        private static string Flags(bool[] f)
        {
            return string.Create(f.Length, f, (span, src) =>
            {
                for (int i = 0; i < span.Length; i++)
                    span[i] = src[i] ? '1' : '0';
            });
        }
    }

    public enum RaptorLegType
    {
        Ride,
        Walk
    }

    public sealed record RaptorLeg(
        RaptorLegType Type,
        int FromStop,
        int ToStop,
        int Departure,
        int Arrival,
        RaptorRoute? Route = null,
        RaptorTrip? Trip = null,
        int BoardPos = 0,
        int AlightPos = 0);

    public sealed record RaptorJourney(
        int Transfers,
        int Departure,
        int Arrival,
        IReadOnlyList<RaptorLeg> Legs);

    public sealed record RaptorOptions
    {
        public int MaxRounds { get; init; } = 8;
        public int DefaultTransferSeconds { get; init; } = 120;
        public int MaxTravelSeconds { get; init; } = 24 * 3600;
    }

    public sealed class Raptor(Timetable tt, RaptorOptions? options = null)
    {
        private const int Inf = int.MaxValue;
        private readonly RaptorOptions _opt = options ?? new RaptorOptions();

        private readonly record struct Label(
            RaptorRoute? Route,
            RaptorTrip? Trip,
            int BoardPos,
            int AlightPos,
            int FromStop,
            int Arrival,
            int Seconds);

        public IReadOnlyList<RaptorJourney> Search(
            int source,
            int target,
            int depTime)
        {
            return Search([source], [target], depTime);
        }

        public IReadOnlyList<RaptorJourney> Search(
            IReadOnlyList<int> sources,
            IReadOnlyList<int> targets,
            int depTime)
        {
            int n = tt.StopCount;

            int[] tau = new int[n];
            int[] best = new int[n];
            int[] roundArr = new int[n];

            Array.Fill(tau, Inf);
            Array.Fill(best, Inf);
            Array.Fill(roundArr, Inf);

            bool[] isTarget = new bool[n];

            foreach (int t in targets)
                isTarget[t] = true;

            if (sources.Any(s => isTarget[s]))
            {
                return
                [
                    new RaptorJourney(
                        0,
                        depTime,
                        depTime,
                        [])
                ];
            }

            int targetBest = depTime + _opt.MaxTravelSeconds;
            int targetStop = -1;
            bool targetImproved = false;

            List<Dictionary<int, Label>> rideLab = [new()];
            List<Dictionary<int, Label>> walkLab = [new()];

            List<int> marked = new List<int>();
            bool[] isMarked = new bool[n];

            void Improve(int p, int arr)
            {
                best[p] = arr;
                Mark(p);

                if (isTarget[p])
                {
                    targetBest = arr;
                    targetStop = p;
                    targetImproved = true;
                }
            }

            foreach (int s in sources)
            {
                if (depTime < best[s])
                {
                    best[s] = depTime;
                    tau[s] = depTime;
                }
            }

            foreach (int s in sources)
            foreach ((int to, int sec) in tt.Footpaths[s])
            {
                int arr = depTime + sec;

                if (arr < Math.Min(best[to], targetBest))
                {
                    Improve(to, arr);
                    walkLab[0][to] = new Label(null, null, 0, 0, s, arr, sec);
                }
            }

            foreach (int s in sources)
                Mark(s);

            foreach (int p in marked)
                tau[p] = best[p];

            List<RaptorJourney> result = new List<RaptorJourney>();

            if (targetImproved)
            {
                result.Add(Reconstruct(
                    rideLab,
                    walkLab,
                    targetStop,
                    0,
                    targetBest,
                    depTime));

                targetImproved = false;
            }

            int[] qPos = new int[tt.Routes.Length];
            Array.Fill(qPos, Inf);

            List<int> qRoutes = new List<int>();
            List<int> touched = new List<int>();

            for (int k = 1; k <= _opt.MaxRounds && marked.Count > 0; k++)
            {
                Dictionary<int, Label> ride = new Dictionary<int, Label>();
                Dictionary<int, Label> walk = new Dictionary<int, Label>();

                rideLab.Add(ride);
                walkLab.Add(walk);

                qRoutes.Clear();

                foreach (int p in marked)
                {
                    isMarked[p] = false;

                    foreach ((int r, int pos) in tt.RoutesAtStop[p])
                    {
                        if (qPos[r] == Inf)
                        {
                            qRoutes.Add(r);
                            qPos[r] = pos;
                        }
                        else if (pos < qPos[r])
                        {
                            qPos[r] = pos;
                        }
                    }
                }

                marked.Clear();
                touched.Clear();

                foreach (int r in qRoutes)
                {
                    RaptorRoute route = tt.Routes[r];
                    RaptorTrip? trip = null;
                    int boardPos = -1;

                    for (int i = qPos[r]; i < route.Stops.Length; i++)
                    {
                        int p = route.Stops[i];

                        if (trip != null && route.CanAlight[i])
                        {
                            int arr = trip.Arr[i];

                            if (arr < Math.Min(best[p], targetBest))
                            {
                                if (roundArr[p] == Inf)
                                    touched.Add(p);

                                roundArr[p] = arr;
                                Improve(p, arr);

                                ride[p] = new Label(
                                    route,
                                    trip,
                                    boardPos,
                                    i,
                                    route.Stops[boardPos],
                                    arr,
                                    0);
                            }
                        }

                        if (route.CanBoard[i] && tau[p] != Inf)
                        {
                            int ready = tau[p] + (k == 1 ? 0 : TransferTime(p));

                            if (trip == null || ready <= trip.Dep[i])
                            {
                                RaptorTrip? t = EarliestTrip(route, i, ready);

                                if (t != null && !ReferenceEquals(t, trip))
                                {
                                    trip = t;
                                    boardPos = i;
                                }
                            }
                        }
                    }

                    qPos[r] = Inf;
                }

                foreach (int p in touched)
                {
                    int a = roundArr[p];

                    foreach ((int to, int sec) in tt.Footpaths[p])
                    {
                        int arr = a + sec;

                        if (arr < Math.Min(best[to], targetBest))
                        {
                            Improve(to, arr);
                            walk[to] = new Label(null, null, 0, 0, p, arr, sec);
                        }
                    }
                }

                foreach (int p in marked)
                    tau[p] = best[p];

                foreach (int p in touched)
                    roundArr[p] = Inf;

                if (targetImproved)
                {
                    result.Add(Reconstruct(
                        rideLab,
                        walkLab,
                        targetStop,
                        k,
                        targetBest,
                        depTime));

                    targetImproved = false;
                }
            }

            return result;

            void Mark(int p)
            {
                if (isMarked[p]) return;
                isMarked[p] = true;
                marked.Add(p);
            }
        }

        public IReadOnlyList<RaptorJourney> SearchNext(
            IReadOnlyList<int> sources,
            IReadOnlyList<int> targets,
            int depTime,
            int count = 5)
        {
            List<RaptorJourney> res = new List<RaptorJourney>();
            int t = depTime;

            for (int iter = 0; iter < count * 3 && res.Count < count; iter++)
            {
                IReadOnlyList<RaptorJourney> js = Search(sources, targets, t);

                if (js.Count == 0)
                    break;

                RaptorJourney fastest = js[^1];

                RaptorLeg? firstRide = fastest.Legs.FirstOrDefault(
                    l => l.Type == RaptorLegType.Ride);

                if (firstRide == null)
                {
                    res.Add(fastest);
                    break;
                }

                res.RemoveAll(x => x.Arrival >= fastest.Arrival);
                res.Add(fastest);

                t = firstRide.Departure + 1;
            }

            return res;
        }

        private int TransferTime(int stop)
        {
            int v = tt.TransferSeconds[stop];

            return v >= 0
                ? v
                : _opt.DefaultTransferSeconds;
        }

        private static RaptorTrip? EarliestTrip(
            RaptorRoute route,
            int pos,
            int t)
        {
            int lo = 0;
            int hi = route.Trips.Length;

            while (lo < hi)
            {
                int mid = (lo + hi) >>> 1;

                if (route.Trips[mid].Dep[pos] >= t)
                    hi = mid;
                else
                    lo = mid + 1;
            }

            return lo < route.Trips.Length
                ? route.Trips[lo]
                : null;
        }

        private static RaptorJourney Reconstruct(
            List<Dictionary<int, Label>> rideLab,
            List<Dictionary<int, Label>> walkLab,
            int target,
            int rounds,
            int arrival,
            int depTime)
        {
            List<RaptorLeg> legs = new List<RaptorLeg>();

            int s = target;
            int r = rounds;
            int rides = 0;

            bool mustRide = false;

            while (true)
            {
                Label found = default;
                bool isWalk = false;
                bool ok = false;

                int j = r;

                for (; j >= 0; j--)
                {
                    if (!mustRide && walkLab[j].TryGetValue(s, out found))
                    {
                        isWalk = true;
                        ok = true;
                        break;
                    }

                    if (rideLab[j].TryGetValue(s, out found))
                    {
                        ok = true;
                        break;
                    }
                }

                if (!ok)
                    break;

                if (isWalk)
                {
                    legs.Add(new RaptorLeg(
                        RaptorLegType.Walk,
                        found.FromStop,
                        s,
                        found.Arrival - found.Seconds,
                        found.Arrival));

                    s = found.FromStop;
                    r = j;
                    mustRide = true;
                }
                else
                {
                    RaptorRoute route = found.Route!;
                    RaptorTrip trip = found.Trip!;

                    legs.Add(new RaptorLeg(
                        RaptorLegType.Ride,
                        found.FromStop,
                        s,
                        trip.Dep[found.BoardPos],
                        trip.Arr[found.AlightPos],
                        route,
                        trip,
                        found.BoardPos,
                        found.AlightPos));

                    rides++;
                    s = found.FromStop;
                    r = j - 1;
                    mustRide = false;
                }
            }

            legs.Reverse();

            int dep = legs.Count > 0
                ? legs[0].Departure
                : depTime;

            return new RaptorJourney(
                Math.Max(0, rides - 1),
                dep,
                arrival,
                legs);
        }
    }

    public interface IJourneyLookup
    {
        Stop GetStop(int stopId);
        Trip GetTrip(int tripId);
        Route GetRoute(int tripId);
        IReadOnlyList<RouteIdsInfo> GetIdsInfos(int tripId);
        IReadOnlyList<StopTime> GetStopTimes(int tripId);
    }

    public sealed class JourneyMapper(IJourneyLookup lookup)
    {
        public Journey? Map(RaptorJourney journey, DateOnly serviceDate)
        {
            if (journey.Legs.Count == 0 ||
                journey.Legs.Any(l => l.Type != RaptorLegType.Ride))
                return null;

            DateTime midnight = serviceDate.ToDateTime(TimeOnly.MinValue);

            List<Leg> legs = journey.Legs
                .Select(l => MapLeg(l, midnight))
                .ToList();

            return new Journey(
                legs[0].FromStop,
                legs[^1].ToStop,
                legs);
        }

        private Leg MapLeg(RaptorLeg l, DateTime midnight)
        {
            RaptorRoute route = l.Route!;
            RaptorTrip trip = l.Trip!;

            int tripId = trip.Id;

            IReadOnlyList<StopTime> stopTimes = lookup.GetStopTimes(tripId);

            if (stopTimes.Count != route.Stops.Length)
            {
                throw new InvalidOperationException(
                    $"Spoj {tripId}: v RAPTORu má {route.Stops.Length} zastávek, ale GetStopTimes vrátil {stopTimes.Count}.");
            }

            int last = route.Stops.Length - 1;

            List<LegStop> stops = new List<LegStop>(route.Stops.Length);

            for (int i = 0; i <= last; i++)
            {
                DateTime? arrival = i == 0
                    ? null
                    : midnight.AddSeconds(trip.Arr[i]);

                DateTime? departure = i == last
                    ? null
                    : midnight.AddSeconds(trip.Dep[i]);

                stops.Add(new LegStop(
                    lookup.GetStop(route.Stops[i]),
                    stopTimes[i],
                    arrival,
                    departure));
            }

            return new Leg(
                lookup.GetTrip(tripId),
                lookup.GetRoute(tripId),
                lookup.GetIdsInfos(tripId),
                stops[l.BoardPos].Stop,
                stops[l.AlightPos].Stop,
                stops,
                midnight.AddSeconds(l.Departure),
                midnight.AddSeconds(l.Arrival));
        }
    }

    public sealed class JourneySearcher(
        Raptor raptor,
        JourneyMapper mapper,
        DateOnly serviceDate)
    {
        public IReadOnlyList<Journey> Search(
            IReadOnlyList<int> fromStopIds,
            IReadOnlyList<int> toStopIds,
            TimeOnly departure,
            int count = 5)
        {
            int depSeconds = (int)departure.ToTimeSpan().TotalSeconds;

            return raptor.SearchNext(
                    fromStopIds,
                    toStopIds,
                    depSeconds,
                    count)
                .Select(j => mapper.Map(j, serviceDate))
                .OfType<Journey>()
                .ToList();
        }
    }

    public static class Demo
    {
        private static string Fmt(int sec)
            => $"{sec / 3600}:{sec % 3600 / 60:00}";

        public static void Run()
        {
            TimetableBuilder b = new TimetableBuilder(6);

            b.AddTrip(
                1,
                [0, 1, 3],
                [T(8, 0), T(8, 20), T(8, 45)],
                [T(8, 0), T(8, 20), T(8, 45)]);

            b.AddTrip(
                2,
                [1, 4, 5],
                [T(8, 30), T(8, 50), T(9, 15)],
                [T(8, 30), T(8, 50), T(9, 15)]);

            b.AddTrip(
                3,
                [3, 5],
                [T(8, 50), T(9, 5)],
                [T(8, 50), T(9, 5)]);

            Raptor raptor = new Raptor(
                b.Build(),
                new RaptorOptions
                {
                    DefaultTransferSeconds = 120
                });

            foreach (RaptorJourney j in raptor.Search(
                source: 0,
                target: 5,
                depTime: T(8, 0)))
            {
                Console.WriteLine(
                    $"Přestupů: {j.Transfers}, odjezd {Fmt(j.Departure)}, příjezd {Fmt(j.Arrival)}");

                foreach (RaptorLeg l in j.Legs)
                {
                    Console.WriteLine(
                        $"  {l.Type} {l.FromStop} -> {l.ToStop} ({Fmt(l.Departure)} – {Fmt(l.Arrival)})");
                }
            }

            return;

            static int T(int h, int m) => h * 3600 + m * 60;
        }
    }
}