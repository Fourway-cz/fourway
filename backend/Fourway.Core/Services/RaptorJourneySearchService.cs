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

/// <summary>Pěší / přestupní spojení mezi dvěma zastávkami (např. nástupiště téže stanice).</summary>
public readonly record struct StopTransfer(object FromStopId, object ToStopId, int Seconds);

public interface IRaptorDataSource
{
    /// <summary>Všechny zastávky. Pořadí určuje indexy v jízdním řádu.</summary>
    Task<IReadOnlyList<Stop>> GetStopsAsync(CancellationToken ct);

    /// <summary>Spoje jedoucí v daný provozní den; časy jsou v sekundách od půlnoci tohoto dne (i &gt; 86400).</summary>
    Task<IReadOnlyList<TripSchedule>> GetTripsAsync(DateOnly serviceDate, CancellationToken ct);

    /// <summary>Volitelné přestupy mezi zastávkami. Výchozí implementace žádné nemá.</summary>
    Task<IReadOnlyList<StopTransfer>> GetTransfersAsync(CancellationToken ct)
        => Task.FromResult<IReadOnlyList<StopTransfer>>([]);
}

public sealed record RaptorServiceOptions
{
    /// <summary>Kolik provozních dnů se drží v paměti.</summary>
    public int MaxCachedDays { get; init; } = 3;

    /// <summary>
    /// Jak daleko do dalšího dne se přidávají spoje, aby šlo večer najít
    /// ranní spoje po půlnoci.
    /// </summary>
    public int NextDayLookaheadSeconds { get; init; } = 6 * 3600;

    public RaptorJourneySearchService.RaptorOptions Raptor { get; init; } = new();
}

public class RaptorJourneySearchService(
    IRaptorDataSource dataSource,
    RaptorServiceOptions? options = null) : IJourneySearchService
{
    private const int SecondsPerDay = 86400;

    private readonly RaptorServiceOptions _options = options ?? new RaptorServiceOptions();
    private readonly ConcurrentDictionary<DateOnly, Lazy<Task<DayData>>> _days = new();

    /// <summary>Zahodí všechny připravené dny (např. po novém importu jízdních řádů).</summary>
    public void Invalidate() => _days.Clear();

    public Task<IReadOnlyCollection<Journey>> SearchAsync(
        Stop fromStop,
        Stop toStop,
        DateTime departureTime,
        int limit,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(fromStop);
        ArgumentNullException.ThrowIfNull(toStop);

        if (Equals(fromStop.Id, toStop.Id))
            return Task.FromResult<IReadOnlyCollection<Journey>>([]);

        return SearchAsync([fromStop], [toStop], departureTime, limit, ct);
    }

    /// <summary>Hledání mezi skupinami zastávek (např. všechna nástupiště jedné stanice).</summary>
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
            return [];

        limit = Math.Min(limit, MaxResults);

        DateOnly day = DateOnly.FromDateTime(departureTime);
        DayData data = await GetDayAsync(day, ct);

        int[] fromIndexes = Resolve(fromStops, data);
        int[] toIndexes = Resolve(toStops, data);

        if (fromIndexes.Length == 0 || toIndexes.Length == 0)
            return [];

        int depSeconds = (int)(departureTime - day.ToDateTime(TimeOnly.MinValue)).TotalSeconds;

        ct.ThrowIfCancellationRequested();

        IReadOnlyList<RaptorJourney> found = data.Raptor.SearchNext(fromIndexes, toIndexes, depSeconds, limit);

        return found
            .Select(j => data.Mapper.Map(j, day))
            .OfType<Journey>()
            .ToList();
    }

    private static int[] Resolve(IEnumerable<Stop> stops, DayData data)
    {
        return stops
            .Select(s => data.StopIndex.TryGetValue(s.Id, out int index) ? index : -1)
            .Where(index => index >= 0)
            .Distinct()
            .ToArray();
    }

    private async Task<DayData> GetDayAsync(DateOnly day, CancellationToken ct)
    {
        Lazy<Task<DayData>> lazy = _days.GetOrAdd(
            day,
            d => new Lazy<Task<DayData>>(() => BuildDayAsync(d)));

        EvictDaysFarFrom(day);

        try
        {
            return await lazy.Value.WaitAsync(ct);
        }
        catch when (lazy is { IsValueCreated: true, Value.IsFaulted: true })
        {
            // Neúspěšné sestavení se necachuje; zrušení volajícího ho ale nepoškodí.
            _days.TryRemove(new KeyValuePair<DateOnly, Lazy<Task<DayData>>>(day, lazy));
            throw;
        }
    }

    private void EvictDaysFarFrom(DateOnly keep)
    {
        while (_days.Count > _options.MaxCachedDays)
        {
            DateOnly victim = _days.Keys
                .Where(k => k != keep)
                .OrderByDescending(k => Math.Abs(k.DayNumber - keep.DayNumber))
                .FirstOrDefault();

            if (victim == default || !_days.TryRemove(victim, out _))
                break;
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
        // CancellationToken.None záměrně: sestavení sdílí více volajících,
        // takže zrušení prvního nesmí shodit ostatní.
        IReadOnlyList<Stop> stops = await dataSource.GetStopsAsync(CancellationToken.None);

        Dictionary<object, int> stopIndex = new(stops.Count);

        for (int i = 0; i < stops.Count; i++)
            stopIndex[stops[i].Id] = i;

        TimetableBuilder builder = new(stops.Count);

        foreach (StopTransfer transfer in await dataSource.GetTransfersAsync(CancellationToken.None))
        {
            if (transfer.Seconds >= 0 &&
                stopIndex.TryGetValue(transfer.FromStopId, out int fromIndex) &&
                stopIndex.TryGetValue(transfer.ToStopId, out int toIndex))
            {
                builder.AddFootpath(fromIndex, toIndex, transfer.Seconds);
            }
        }

        List<TripSchedule> trips = [];
        int skipped = 0;

        foreach (TripSchedule t in await dataSource.GetTripsAsync(day, CancellationToken.None))
            TryAdd(t, 0);

        foreach (TripSchedule t in await dataSource.GetTripsAsync(day.AddDays(-1), CancellationToken.None))
            TryAdd(t, -SecondsPerDay);

        foreach (TripSchedule t in await dataSource.GetTripsAsync(day.AddDays(1), CancellationToken.None))
            TryAdd(t, SecondsPerDay);

        if (skipped > MaxLoggedSkips)
            Trace.TraceWarning($"RAPTOR {day}: celkem přeskočeno {skipped} spojů.");

        Raptor raptor = new(builder.Build(), _options.Raptor);
        JourneyMapper mapper = new(new DayLookup(stops, trips));

        return new DayData(raptor, mapper, stopIndex);

        void Skip(string reason, TripSchedule t)
        {
            skipped++;

            if (skipped <= MaxLoggedSkips)
                Trace.TraceWarning($"Spoj přeskočen ({reason}): {t.Trip}");
        }

        void TryAdd(TripSchedule t, int shift)
        {
            int n = t.StopTimes.Count;

            if (n < 2 ||
                t.ArrivalSeconds.Length != n ||
                t.DepartureSeconds.Length != n)
            {
                Skip("špatný počet zastávek nebo časů", t);
                return;
            }

            // Spoj z předchozího dne má smysl jen tehdy, když zasahuje do dnešního dne.
            if (t.ArrivalSeconds[n - 1] + shift < 0)
                return;

            // Ze zítřka bereme jen ranní okno.
            if (shift > 0 && t.DepartureSeconds[0] + shift > SecondsPerDay + _options.NextDayLookaheadSeconds)
                return;

            int[] idx = new int[n];

            for (int i = 0; i < n; i++)
            {
                if (stopIndex.TryGetValue(t.StopTimes[i].StopId, out idx[i]))
                    continue;

                Skip($"neznámá zastávka na pozici {i}", t);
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

                // Index v trips musí odpovídat id spoje v RAPTORu.
                trips.Add(t);
            }
            catch (ArgumentException ex)
            {
                Skip(ex.Message, t);
            }
        }

        static int[] Shift(int[] values, int shift)
        {
            return shift == 0
                ? values
                : Array.ConvertAll(values, value => value + shift);
        }
    }

    private const int MaxLoggedSkips = 10;
    private const int MaxResults = 50;

    // ------------------------------------------------------------------
    //  Datový model jízdního řádu
    // ------------------------------------------------------------------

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
            public readonly List<RaptorTrip> Trips = [];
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

        /// <summary>Jednosměrné pěší spojení; pro obousměrné zavolat dvakrát.</summary>
        public void AddFootpath(int fromStop, int toStop, int seconds)
        {
            if ((uint)fromStop >= (uint)_stopCount || (uint)toStop >= (uint)_stopCount)
                throw new ArgumentException($"Neplatný přestup {fromStop} -> {toStop}.");

            if (seconds < 0)
                throw new ArgumentOutOfRangeException(nameof(seconds));

            if (fromStop != toStop)
                _foot[fromStop].Add(new Footpath(toStop, seconds));
        }

        /// <summary>Minimální čas na přestup na dané zastávce (výchozí je z RaptorOptions).</summary>
        public void SetTransferSeconds(int stop, int seconds)
        {
            if ((uint)stop >= (uint)_stopCount)
                throw new ArgumentOutOfRangeException(nameof(stop));

            if (seconds < 0)
                throw new ArgumentOutOfRangeException(nameof(seconds));

            _transfer[stop] = seconds;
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

            if (!_patterns.TryGetValue(key, out Pattern? p))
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
            List<RaptorRoute> routes = [];
            List<(int, int)>[] at = new List<(int, int)>[_stopCount];

            for (int s = 0; s < _stopCount; s++)
                at[s] = [];

            foreach (Pattern p in _patterns.Values)
            {
                List<RaptorTrip> sorted = p.Trips
                    .OrderBy(t => t.Dep[0])
                    .ThenBy(t => t.Arr[^1])
                    .ToList();

                // Každá "trasa" v RAPTORu nesmí obsahovat předjíždějící se spoje.
                List<List<RaptorTrip>> buckets = [];

                foreach (RaptorTrip t in sorted)
                {
                    List<RaptorTrip>? bucket = buckets.FirstOrDefault(b => !Overtakes(b[^1], t));

                    if (bucket is null)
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
            for (int i = 0; i < prev.Dep.Length; i++)
            {
                if (next.Dep[i] < prev.Dep[i] || next.Arr[i] < prev.Arr[i])
                    return true;
            }

            return false;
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

    // ------------------------------------------------------------------
    //  Výsledky
    // ------------------------------------------------------------------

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

    /// <param name="Departure">
    /// Nejpozdější čas, kdy je nutné vyrazit (pěší úsek před první jízdou se
    /// počítá dovnitř), případně odjezd prvního spoje.
    /// </param>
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

        /// <summary>Strop pro tranzitivní uzávěr pěších spojení.</summary>
        public int MaxWalkSeconds { get; init; } = 15 * 60;
    }

    // ------------------------------------------------------------------
    //  Algoritmus RAPTOR
    // ------------------------------------------------------------------

    public sealed class Raptor
    {
        private const int Inf = int.MaxValue;

        private readonly Timetable _tt;
        private readonly RaptorOptions _opt;
        private readonly int[] _transfer;
        private readonly Footpath[][] _walk;
        private readonly ConcurrentBag<State> _pool = new();

        public Raptor(Timetable tt, RaptorOptions? options = null)
        {
            _tt = tt ?? throw new ArgumentNullException(nameof(tt));
            _opt = ValidateOptions(options ?? new RaptorOptions());

            int n = tt.StopCount;

            if (n < 0 || tt.RoutesAtStop.Length != n || tt.Footpaths.Length != n ||
                tt.TransferSeconds.Length != n)
                throw new InvalidOperationException("Jízdní řád obsahuje nekonzistentní indexy zastávek.");

            _transfer = new int[n];

            for (int i = 0; i < n; i++)
            {
                _transfer[i] = tt.TransferSeconds[i] >= 0
                    ? tt.TransferSeconds[i]
                    : _opt.DefaultTransferSeconds;
            }

            _walk = BuildWalkClosure(tt, _opt.MaxWalkSeconds);
        }

        private static RaptorOptions ValidateOptions(RaptorOptions options)
        {
            if (options.MaxRounds < 0)
                throw new ArgumentOutOfRangeException(nameof(options.MaxRounds));

            if (options.DefaultTransferSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(options.DefaultTransferSeconds));

            if (options.MaxTravelSeconds <= 0)
                throw new ArgumentOutOfRangeException(nameof(options.MaxTravelSeconds));

            if (options.MaxWalkSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(options.MaxWalkSeconds));

            return options;
        }

        /// <summary>
        /// Uzel ve stromu nalezené cesty. Odkaz na předchozí uzel umožňuje přesnou
        /// rekonstrukci bez ohledu na to, v jakém kole bylo které zlepšení nalezeno.
        /// </summary>
        private sealed class Label(int arrival, int rides, Label? parent, RaptorLeg? leg)
        {
            public int Arrival { get; } = arrival;

            /// <summary>Počet jízd vozidlem na cestě k tomuto uzlu.</summary>
            public int Rides { get; } = rides;

            public Label? Parent { get; } = parent;
            public RaptorLeg? Leg { get; } = leg;
        }

        /// <summary>
        /// Pracovní stav jednoho průchodu. Instance se poolují a před vrácením se
        /// uklízí jen dotčené položky, takže hledání nealokuje pole velikosti sítě.
        /// </summary>
        private sealed class State
        {
            public readonly int[] Best;
            public readonly Label?[] Labels;
            public readonly bool[] IsMarked;
            public readonly int[] Tau;
            public readonly Label?[] TauLabels;
            public readonly bool[] IsTarget;
            public readonly int[] QueuePos;
            public readonly Label?[] TargetByRide;

            public List<int> Marked = [];
            public List<int> Spare = [];
            public readonly List<int> Dirty = [];
            public readonly List<int> TargetStops = [];
            public readonly List<int> QueuedRoutes = [];

            public int TargetBest = Inf;

            public State(int stopCount, int routeCount, int maxRounds)
            {
                Best = new int[stopCount];
                Tau = new int[stopCount];
                QueuePos = new int[routeCount];
                Array.Fill(Best, Inf);
                Array.Fill(Tau, Inf);
                Array.Fill(QueuePos, Inf);

                Labels = new Label?[stopCount];
                TauLabels = new Label?[stopCount];
                IsMarked = new bool[stopCount];
                IsTarget = new bool[stopCount];
                TargetByRide = new Label?[maxRounds + 2];
            }

            public void Reset()
            {
                foreach (int p in Dirty)
                {
                    Best[p] = Inf;
                    Labels[p] = null;
                }

                Dirty.Clear();

                foreach (int p in Marked)
                    IsMarked[p] = false;

                Marked.Clear();
                Spare.Clear();

                foreach (int t in TargetStops)
                    IsTarget[t] = false;

                TargetStops.Clear();
                Array.Clear(TargetByRide);
                TargetBest = Inf;
            }
        }

        private State Rent()
            => _pool.TryTake(out State? state)
                ? state
                : new State(_tt.StopCount, _tt.Routes.Length, _opt.MaxRounds);

        private void Return(State state)
        {
            state.Reset();
            _pool.Add(state);
        }

        // --------------------------------------------------------------
        //  Jedno hledání: nedominované (příjezd × počet jízd) od času depTime
        // --------------------------------------------------------------

        public IReadOnlyList<RaptorJourney> Search(int source, int target, int depTime)
            => Search([source], [target], depTime);

        /// <summary>
        /// Nejdříve příjezd pro každý počet přestupů, řazeno podle příjezdu.
        /// </summary>
        public IReadOnlyList<RaptorJourney> Search(
            IReadOnlyList<int> sources,
            IReadOnlyList<int> targets,
            int depTime)
        {
            ValidateEndpoints(sources, targets);

            if (sources.Count == 0 || targets.Count == 0)
                return [];

            if (Overlaps(sources, targets))
                return [new RaptorJourney(0, depTime, depTime, [])];

            State state = Rent();

            Initialize(state, sources, targets, depTime);
            RunRounds(state);

            IReadOnlyList<RaptorJourney> result = BuildResult(state, depTime);

            // Při výjimce se stav do poolu nevrací, takže se nikdy nepoužije špinavý.
            Return(state);
            return result;
        }

        /// <summary>
        /// Vrátí až <paramref name="count"/> nedominovaných spojení seřazených podle odjezdu
        /// (podobně jako seznam "další spoje" v jízdních řádech). Opakuje hledání
        /// s časem posunutým za odjezd nejdřívějšího nalezeného spojení; spojení, které
        /// odjíždí později a nepřijede později, to dřívější vytlačí.
        /// </summary>
        public IReadOnlyList<RaptorJourney> SearchNext(
            IReadOnlyList<int> sources,
            IReadOnlyList<int> targets,
            int depTime,
            int count = 5)
        {
            ArgumentNullException.ThrowIfNull(sources);
            ArgumentNullException.ThrowIfNull(targets);

            if (count <= 0 || sources.Count == 0 || targets.Count == 0)
                return [];

            List<RaptorJourney> kept = [];
            int t = depTime;
            int maxIterations = Math.Max(8, count * 6);

            for (int iteration = 0; iteration < maxIterations; iteration++)
            {
                IReadOnlyList<RaptorJourney> found = Search(sources, targets, t);

                if (found.Count == 0)
                    break;

                // Zdroj a cíl splývají; není co dál hledat.
                if (found[0].Legs.Count == 0)
                    return found;

                int fastest = Inf;
                int earliestDeparture = Inf;

                foreach (RaptorJourney journey in found)
                {
                    if (!HasRide(journey))
                        continue;

                    fastest = Math.Min(fastest, journey.Arrival);
                    earliestDeparture = Math.Min(earliestDeparture, journey.Departure);
                    AddNonDominated(kept, journey);
                }

                // Pěšky je to rychleji než jakoukoli jízdou, nebo nic nejede.
                if (earliestDeparture == Inf)
                    break;

                // Budoucí spojení přijedou nejdřív v čase 'fastest', takže
                // spojení s dřívějším příjezdem už nikdo nevytlačí.
                int settled = 0;

                foreach (RaptorJourney k in kept)
                {
                    if (k.Arrival < fastest)
                        settled++;
                }

                if (settled >= count)
                    break;

                t = Math.Max(t + 1, earliestDeparture + 1);
            }

            kept.Sort(static (a, b) =>
            {
                int c = a.Departure.CompareTo(b.Departure);
                return c != 0 ? c : a.Arrival.CompareTo(b.Arrival);
            });

            return kept.Count <= count ? kept : kept.GetRange(0, count);
        }

        private static bool HasRide(RaptorJourney journey)
        {
            foreach (RaptorLeg leg in journey.Legs)
            {
                if (leg.Type == RaptorLegType.Ride)
                    return true;
            }

            return false;
        }

        private static void AddNonDominated(List<RaptorJourney> kept, RaptorJourney candidate)
        {
            foreach (RaptorJourney k in kept)
            {
                if (Dominates(k, candidate) || SameQuality(k, candidate))
                    return;
            }

            kept.RemoveAll(k => Dominates(candidate, k));
            kept.Add(candidate);
        }

        private static bool Dominates(RaptorJourney a, RaptorJourney b)
        {
            return a.Departure >= b.Departure &&
                   a.Arrival <= b.Arrival &&
                   (a.Departure > b.Departure || a.Arrival < b.Arrival || a.Transfers < b.Transfers);
        }

        private static bool SameQuality(RaptorJourney a, RaptorJourney b)
        {
            return a.Departure == b.Departure &&
                   a.Arrival == b.Arrival &&
                   a.Transfers == b.Transfers;
        }

        // --------------------------------------------------------------
        //  Jádro
        // --------------------------------------------------------------

        private void ValidateEndpoints(IReadOnlyList<int> sources, IReadOnlyList<int> targets)
        {
            ArgumentNullException.ThrowIfNull(sources);
            ArgumentNullException.ThrowIfNull(targets);

            int n = _tt.StopCount;

            foreach (int s in sources)
            {
                if ((uint)s >= (uint)n)
                    throw new ArgumentOutOfRangeException(nameof(sources), $"Neplatný index výchozí zastávky: {s}.");
            }

            foreach (int t in targets)
            {
                if ((uint)t >= (uint)n)
                    throw new ArgumentOutOfRangeException(nameof(targets), $"Neplatný index cílové zastávky: {t}.");
            }
        }

        private static bool Overlaps(IReadOnlyList<int> sources, IReadOnlyList<int> targets)
        {
            foreach (int s in sources)
            {
                foreach (int t in targets)
                {
                    if (s == t)
                        return true;
                }
            }

            return false;
        }

        private void Initialize(
            State st,
            IReadOnlyList<int> sources,
            IReadOnlyList<int> targets,
            int depTime)
        {
            st.TargetBest = depTime + _opt.MaxTravelSeconds;

            foreach (int t in targets)
            {
                if (st.IsTarget[t])
                    continue;

                st.IsTarget[t] = true;
                st.TargetStops.Add(t);
            }

            foreach (int s in sources)
                Improve(st, s, depTime, new Label(depTime, 0, null, null));

            // _walk je tranzitivní uzávěr, jedno uvolnění pokryje i řetězené přesuny.
            foreach (int s in sources)
            {
                Label? sourceLabel = st.Labels[s];

                if (sourceLabel is null)
                    continue;

                foreach (Footpath f in _walk[s])
                {
                    int arrival = sourceLabel.Arrival + f.Seconds;
                    RaptorLeg leg = new(RaptorLegType.Walk, s, f.To, sourceLabel.Arrival, arrival);

                    Improve(st, f.To, arrival, new Label(arrival, 0, sourceLabel, leg));
                }
            }
        }

        private void RunRounds(State st)
        {
            for (int k = 1; k <= _opt.MaxRounds && st.Marked.Count > 0; k++)
            {
                List<int> current = st.Marked;
                st.Marked = st.Spare;
                st.Spare = current;
                st.QueuedRoutes.Clear();

                foreach (int p in current)
                {
                    st.IsMarked[p] = false;
                    st.Tau[p] = st.Best[p];
                    st.TauLabels[p] = st.Labels[p];

                    foreach ((int r, int pos) in _tt.RoutesAtStop[p])
                    {
                        if (st.QueuePos[r] == Inf)
                        {
                            st.QueuedRoutes.Add(r);
                            st.QueuePos[r] = pos;
                        }
                        else if (pos < st.QueuePos[r])
                        {
                            st.QueuePos[r] = pos;
                        }
                    }
                }

                foreach (int r in st.QueuedRoutes)
                {
                    RaptorRoute route = _tt.Routes[r];
                    RaptorTrip? trip = null;
                    int boardPos = -1;
                    Label? boardLabel = null;

                    for (int i = st.QueuePos[r]; i < route.Stops.Length; i++)
                    {
                        int p = route.Stops[i];

                        if (trip is not null && route.CanAlight[i])
                        {
                            int arrival = trip.Arr[i];

                            if (arrival < st.Best[p] && arrival < st.TargetBest)
                            {
                                RaptorLeg leg = new(
                                    RaptorLegType.Ride,
                                    route.Stops[boardPos],
                                    p,
                                    trip.Dep[boardPos],
                                    arrival,
                                    route,
                                    trip,
                                    boardPos,
                                    i);

                                Label label = new(arrival, boardLabel!.Rides + 1, boardLabel, leg);
                                Improve(st, p, arrival, label);
                            }
                        }

                        // Tau obsahuje jen zastávky zlepšené v předchozím kole, takže
                        // se v jednom kole nenastoupí dvakrát.
                        if (route.CanBoard[i] && st.Tau[p] != Inf && st.Tau[p] < st.TargetBest)
                        {
                            int ready = st.Tau[p] + BoardingBuffer(st, p, k);

                            // Dokud nemáme spoj, nebo jsme se na zastávku dostali včas
                            // na dřívější spoj, zkusíme nástup. Jinak zůstáváme v aktuálním.
                            if (trip is null || ready <= trip.Dep[i])
                            {
                                RaptorTrip? candidate = EarliestTrip(route, i, ready);

                                if (candidate is not null && !ReferenceEquals(candidate, trip))
                                {
                                    trip = candidate;
                                    boardPos = i;
                                    boardLabel = st.TauLabels[p];
                                }
                            }
                        }
                    }

                    st.QueuePos[r] = Inf;
                }

                RelaxFootpaths(st);

                foreach (int p in current)
                {
                    st.Tau[p] = Inf;
                    st.TauLabels[p] = null;
                }

                current.Clear();
            }
        }

        /// <summary>
        /// Rezerva na přestup. V prvním kole (nástup u zdroje) a po pěším přesunu se
        /// nepřidává, protože čas chůze už je započítán.
        /// </summary>
        private int BoardingBuffer(State st, int stop, int round)
        {
            if (round == 1 || st.TauLabels[stop]?.Leg?.Type == RaptorLegType.Walk)
                return 0;

            return _transfer[stop];
        }

        private void RelaxFootpaths(State st)
        {
            // Zlepšení z uvolnění se přidávají na konec Marked; procházíme jen původní část.
            int count = st.Marked.Count;

            for (int idx = 0; idx < count; idx++)
            {
                int p = st.Marked[idx];
                Footpath[] walks = _walk[p];

                if (walks.Length == 0)
                    continue;

                Label parent = st.Labels[p]!;

                foreach (Footpath f in walks)
                {
                    int arrival = parent.Arrival + f.Seconds;
                    RaptorLeg leg = new(RaptorLegType.Walk, p, f.To, parent.Arrival, arrival);

                    Improve(st, f.To, arrival, new Label(arrival, parent.Rides, parent, leg));
                }
            }
        }

        private static void Improve(State st, int stop, int arrival, Label label)
        {
            if (arrival >= st.Best[stop] || arrival >= st.TargetBest)
                return;

            if (st.Best[stop] == Inf)
                st.Dirty.Add(stop);

            st.Best[stop] = arrival;
            st.Labels[stop] = label;

            if (st.IsTarget[stop])
            {
                st.TargetBest = arrival;

                if ((uint)label.Rides < (uint)st.TargetByRide.Length)
                    st.TargetByRide[label.Rides] = label;
            }

            if (!st.IsMarked[stop])
            {
                st.IsMarked[stop] = true;
                st.Marked.Add(stop);
            }
        }

        private static IReadOnlyList<RaptorJourney> BuildResult(State st, int depTime)
        {
            List<RaptorJourney> result = [];

            foreach (Label? label in st.TargetByRide)
            {
                if (label is not null)
                    result.Add(Reconstruct(label, depTime));
            }

            result.Sort(static (a, b) =>
            {
                int c = a.Arrival.CompareTo(b.Arrival);
                return c != 0 ? c : a.Transfers.CompareTo(b.Transfers);
            });

            return result;
        }

        private static RaptorJourney Reconstruct(Label target, int depTime)
        {
            List<RaptorLeg> legs = [];

            for (Label? label = target; label is not null; label = label.Parent)
            {
                if (label.Leg is { } leg)
                    legs.Add(leg);
            }

            legs.Reverse();

            int departure = depTime;
            int firstRide = legs.FindIndex(l => l.Type == RaptorLegType.Ride);

            if (firstRide >= 0)
            {
                // Chůze před první jízdou může začít později, než je depTime.
                int walked = 0;

                for (int i = 0; i < firstRide; i++)
                    walked += legs[i].Arrival - legs[i].Departure;

                departure = legs[firstRide].Departure - walked;
            }
            else if (legs.Count > 0)
            {
                departure = legs[0].Departure;
            }

            return new RaptorJourney(
                Math.Max(0, target.Rides - 1),
                departure,
                target.Arrival,
                legs);
        }

        private static RaptorTrip? EarliestTrip(RaptorRoute route, int pos, int t)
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

        private static Footpath[][] BuildWalkClosure(Timetable tt, int maxSeconds)
        {
            Footpath[][] closure = new Footpath[tt.StopCount][];
            Dictionary<int, int> distance = new();
            PriorityQueue<int, int> queue = new();

            for (int s = 0; s < tt.StopCount; s++)
            {
                if (tt.Footpaths[s].Length == 0)
                {
                    closure[s] = [];
                    continue;
                }

                distance.Clear();
                queue.Clear();
                distance[s] = 0;
                queue.Enqueue(s, 0);

                while (queue.TryDequeue(out int stop, out int seconds))
                {
                    if (distance[stop] != seconds)
                        continue;

                    foreach (Footpath f in tt.Footpaths[stop])
                    {
                        if (f.Seconds < 0 || (uint)f.To >= (uint)tt.StopCount)
                            continue;

                        int next = seconds + f.Seconds;

                        if (next > maxSeconds)
                            continue;

                        if (distance.TryGetValue(f.To, out int known) && known <= next)
                            continue;

                        distance[f.To] = next;
                        queue.Enqueue(f.To, next);
                    }
                }

                closure[s] = distance
                    .Where(pair => pair.Key != s)
                    .Select(pair => new Footpath(pair.Key, pair.Value))
                    .ToArray();
            }

            return closure;
        }
    }

    // ------------------------------------------------------------------
    //  Mapování na doménový model
    // ------------------------------------------------------------------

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
        /// <summary>
        /// Doménový <see cref="Journey"/> zná jen jízdy. Pěší úseky (přestup mezi
        /// nástupišti) jsou proto implicitní: navazující jízdy mají jen různou
        /// výstupní a nástupní zastávku. Cesty bez jediné jízdy se nemapují.
        /// </summary>
        public Journey? Map(RaptorJourney journey, DateOnly serviceDate)
        {
            DateTime midnight = serviceDate.ToDateTime(TimeOnly.MinValue);
            List<Leg> legs = [];

            foreach (RaptorLeg l in journey.Legs)
            {
                if (l is { Type: RaptorLegType.Ride, Route: not null, Trip: not null })
                    legs.Add(MapLeg(l, midnight));
            }

            return legs.Count == 0
                ? null
                : new Journey(legs[0].FromStop, legs[^1].ToStop, legs);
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

            List<LegStop> stops = new(route.Stops.Length);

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

        private static int T(int h, int m) => h * 3600 + m * 60;

        public static void Run()
        {
            TimetableBuilder b = new(6);

            b.AddTrip(1, [0, 1, 3], [T(8, 0), T(8, 20), T(8, 45)], [T(8, 0), T(8, 20), T(8, 45)]);
            b.AddTrip(2, [1, 4, 5], [T(8, 30), T(8, 50), T(9, 15)], [T(8, 30), T(8, 50), T(9, 15)]);
            b.AddTrip(3, [3, 5], [T(8, 50), T(9, 5)], [T(8, 50), T(9, 5)]);

            // Pozdější alternativa, aby SearchNext měl z čeho vybírat.
            b.AddTrip(4, [0, 1, 3], [T(9, 0), T(9, 20), T(9, 45)], [T(9, 0), T(9, 20), T(9, 45)]);
            b.AddTrip(5, [3, 5], [T(9, 50), T(10, 5)], [T(9, 50), T(10, 5)]);

            Raptor raptor = new(b.Build(), new RaptorOptions { DefaultTransferSeconds = 120 });

            foreach (RaptorJourney j in raptor.SearchNext([0], [5], T(8, 0)))
            {
                Console.WriteLine(
                    $"Přestupů: {j.Transfers}, odjezd {Fmt(j.Departure)}, příjezd {Fmt(j.Arrival)}");

                foreach (RaptorLeg l in j.Legs)
                {
                    Console.WriteLine(
                        $"  {l.Type} {l.FromStop} -> {l.ToStop} ({Fmt(l.Departure)} – {Fmt(l.Arrival)})");
                }
            }
        }
    }
}