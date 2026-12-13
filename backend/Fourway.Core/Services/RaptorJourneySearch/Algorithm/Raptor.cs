namespace Fourway.Core.Services;

// RAPTOR: každé kolo přidá jednu jízdu vozidlem. Best[stop] je nejlepší známý
// příjezd, Tau[stop] příjezd z předchozího kola (aby se v kole nenastoupilo dvakrát).
internal sealed class Raptor
{
    private const int Inf = int.MaxValue;

    private readonly Timetable _timetable;
    private readonly RaptorOptions _options;
    private readonly int[] _transferSeconds;
    private readonly Footpath[][] _walk;

    public Raptor(Timetable timetable, RaptorOptions? options = null)
    {
        if (timetable == null)
            throw new ArgumentNullException(nameof(timetable));

        _timetable = timetable;
        _options = options ?? new RaptorOptions();
        ValidateOptions(_options);

        int stopCount = timetable.StopCount;

        if (stopCount < 0 ||
            timetable.RoutesAtStop.Length != stopCount ||
            timetable.Footpaths.Length != stopCount ||
            timetable.TransferSeconds.Length != stopCount)
        {
            throw new InvalidOperationException("Jízdní řád obsahuje nekonzistentní indexy zastávek.");
        }

        // -1 v jízdním řádu znamená "použij výchozí čas na přestup".
        _transferSeconds = new int[stopCount];

        for (int i = 0; i < stopCount; i++)
        {
            if (timetable.TransferSeconds[i] >= 0)
                _transferSeconds[i] = timetable.TransferSeconds[i];
            else
                _transferSeconds[i] = _options.DefaultTransferSeconds;
        }

        _walk = BuildWalkClosure(timetable, _options.MaxWalkSeconds);
    }

    private static void ValidateOptions(RaptorOptions options)
    {
        if (options.MaxRounds < 0)
            throw new ArgumentOutOfRangeException(nameof(options.MaxRounds));

        if (options.DefaultTransferSeconds < 0)
            throw new ArgumentOutOfRangeException(nameof(options.DefaultTransferSeconds));

        if (options.MaxTravelSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(options.MaxTravelSeconds));

        if (options.MaxWalkSeconds < 0)
            throw new ArgumentOutOfRangeException(nameof(options.MaxWalkSeconds));
    }

    public IReadOnlyList<RaptorJourney> Search(int source, int target, int depTime)
    {
        return Search(new int[] { source }, new int[] { target }, depTime);
    }

    public IReadOnlyList<RaptorJourney> Search(
        IReadOnlyList<int> sources,
        IReadOnlyList<int> targets,
        int depTime)
    {
        ValidateEndpoints(sources, targets);

        if (sources.Count == 0 || targets.Count == 0)
            return new List<RaptorJourney>();

        // Výchozí a cílová zastávka jsou stejné: cesta má nulovou délku.
        if (Overlaps(sources, targets))
        {
            return new List<RaptorJourney>
            {
                new RaptorJourney(0, depTime, depTime, new List<RaptorLeg>())
            };
        }

        RaptorState state = new RaptorState(
            _timetable.StopCount,
            _timetable.Routes.Length,
            _options.MaxRounds);

        Initialize(state, sources, targets, depTime);
        RunRounds(state);

        return BuildResult(state, depTime);
    }

    // Jedno hledání vrátí jen nejrychlejší příjezd pro každý počet jízd, proto se
    // hledá opakovaně s časem posunutým za odjezd nejdřívějšího nalezeného spojení.
    public IReadOnlyList<RaptorJourney> SearchNext(
        IReadOnlyList<int> sources,
        IReadOnlyList<int> targets,
        int depTime,
        int count = 5)
    {
        if (sources == null)
            throw new ArgumentNullException(nameof(sources));

        if (targets == null)
            throw new ArgumentNullException(nameof(targets));

        if (count <= 0 || sources.Count == 0 || targets.Count == 0)
            return new List<RaptorJourney>();

        List<RaptorJourney> kept = new List<RaptorJourney>();
        int time = depTime;
        int maxIterations = Math.Max(8, count * 6);

        for (int iteration = 0; iteration < maxIterations; iteration++)
        {
            IReadOnlyList<RaptorJourney> found = Search(sources, targets, time);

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

            // Budoucí spojení přijedou nejdřív v čase 'fastest', takže spojení
            // s dřívějším příjezdem už nikdo nevytlačí.
            int settled = 0;

            foreach (RaptorJourney journey in kept)
            {
                if (journey.Arrival < fastest)
                    settled++;
            }

            if (settled >= count)
                break;

            time = Math.Max(time + 1, earliestDeparture + 1);
        }

        kept.Sort(CompareJourneys);

        if (kept.Count <= count)
            return kept;

        return kept.GetRange(0, count);
    }

    private static int CompareJourneys(RaptorJourney a, RaptorJourney b)
    {
        int result = a.Departure.CompareTo(b.Departure);

        if (result != 0)
            return result;

        return a.Arrival.CompareTo(b.Arrival);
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
        foreach (RaptorJourney journey in kept)
        {
            if (Dominates(journey, candidate) || SameQuality(journey, candidate))
                return;
        }

        for (int i = kept.Count - 1; i >= 0; i--)
        {
            if (Dominates(candidate, kept[i]))
                kept.RemoveAt(i);
        }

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

    private void ValidateEndpoints(IReadOnlyList<int> sources, IReadOnlyList<int> targets)
    {
        if (sources == null)
            throw new ArgumentNullException(nameof(sources));

        if (targets == null)
            throw new ArgumentNullException(nameof(targets));

        int stopCount = _timetable.StopCount;

        foreach (int source in sources)
        {
            if (source < 0 || source >= stopCount)
                throw new ArgumentOutOfRangeException(nameof(sources), "Neplatný index výchozí zastávky: " + source + ".");
        }

        foreach (int target in targets)
        {
            if (target < 0 || target >= stopCount)
                throw new ArgumentOutOfRangeException(nameof(targets), "Neplatný index cílové zastávky: " + target + ".");
        }
    }

    private static bool Overlaps(IReadOnlyList<int> sources, IReadOnlyList<int> targets)
    {
        foreach (int source in sources)
        {
            foreach (int target in targets)
            {
                if (source == target)
                    return true;
            }
        }

        return false;
    }

    private void Initialize(
        RaptorState state,
        IReadOnlyList<int> sources,
        IReadOnlyList<int> targets,
        int depTime)
    {
        state.TargetBest = depTime + _options.MaxTravelSeconds;

        foreach (int target in targets)
            state.IsTarget[target] = true;

        foreach (int source in sources)
            Improve(state, source, depTime, new RaptorLabel(depTime, 0, null, null));

        // _walk je tranzitivní uzávěr, jedno uvolnění pokryje i řetězené přesuny.
        foreach (int source in sources)
        {
            RaptorLabel? sourceLabel = state.Labels[source];

            if (sourceLabel == null)
                continue;

            foreach (Footpath footpath in _walk[source])
            {
                int arrival = sourceLabel.Arrival + footpath.Seconds;

                RaptorLeg leg = new RaptorLeg(
                    RaptorLegType.Walk,
                    source,
                    footpath.To,
                    sourceLabel.Arrival,
                    arrival);

                Improve(state, footpath.To, arrival, new RaptorLabel(arrival, 0, sourceLabel, leg));
            }
        }
    }

    private void RunRounds(RaptorState state)
    {
        for (int round = 1; round <= _options.MaxRounds && state.Marked.Count > 0; round++)
        {
            List<int> current = state.Marked;
            state.Marked = state.Spare;
            state.Spare = current;
            state.QueuedRoutes.Clear();

            foreach (int stop in current)
            {
                state.IsMarked[stop] = false;
                state.Tau[stop] = state.Best[stop];
                state.TauLabels[stop] = state.Labels[stop];

                foreach (RouteAtStop boarding in _timetable.RoutesAtStop[stop])
                {
                    if (state.QueuePos[boarding.Route] == Inf)
                    {
                        state.QueuedRoutes.Add(boarding.Route);
                        state.QueuePos[boarding.Route] = boarding.Position;
                    }
                    else if (boarding.Position < state.QueuePos[boarding.Route])
                    {
                        state.QueuePos[boarding.Route] = boarding.Position;
                    }
                }
            }

            foreach (int routeId in state.QueuedRoutes)
            {
                RaptorRoute route = _timetable.Routes[routeId];
                RaptorTrip? trip = null;
                int boardPosition = -1;
                RaptorLabel? boardLabel = null;

                for (int i = state.QueuePos[routeId]; i < route.Stops.Length; i++)
                {
                    int stop = route.Stops[i];

                    if (trip != null && boardLabel != null && route.CanAlight[i])
                    {
                        int arrival = trip.Arr[i];

                        if (arrival < state.Best[stop] && arrival < state.TargetBest)
                        {
                            RaptorLeg leg = new RaptorLeg(
                                RaptorLegType.Ride,
                                route.Stops[boardPosition],
                                stop,
                                trip.Dep[boardPosition],
                                arrival,
                                route,
                                trip,
                                boardPosition,
                                i);

                            RaptorLabel label = new RaptorLabel(
                                arrival,
                                boardLabel.Rides + 1,
                                boardLabel,
                                leg);

                            Improve(state, stop, arrival, label);
                        }
                    }

                    // Tau obsahuje jen zastávky zlepšené v předchozím kole, takže
                    // se v jednom kole nenastoupí dvakrát.
                    if (route.CanBoard[i] &&
                        state.Tau[stop] != Inf &&
                        state.Tau[stop] < state.TargetBest)
                    {
                        int ready = state.Tau[stop] + BoardingBuffer(state, stop, round);

                        // Dokud nemáme spoj, nebo jsme se na zastávku dostali včas
                        // na dřívější spoj, zkusíme nástup. Jinak zůstáváme v aktuálním.
                        if (trip == null || ready <= trip.Dep[i])
                        {
                            RaptorTrip? candidate = EarliestTrip(route, i, ready);

                            if (candidate != null && candidate != trip)
                            {
                                trip = candidate;
                                boardPosition = i;
                                boardLabel = state.TauLabels[stop];
                            }
                        }
                    }
                }

                state.QueuePos[routeId] = Inf;
            }

            RelaxFootpaths(state);

            foreach (int stop in current)
            {
                state.Tau[stop] = Inf;
                state.TauLabels[stop] = null;
            }

            current.Clear();
        }
    }

    // V 1. kole a po chůzi se rezerva nepřidává, protože čas chůze už je v Tau.
    private int BoardingBuffer(RaptorState state, int stop, int round)
    {
        if (round == 1)
            return 0;

        RaptorLabel? label = state.TauLabels[stop];

        if (label != null && label.Leg != null && label.Leg.Type == RaptorLegType.Walk)
            return 0;

        return _transferSeconds[stop];
    }

    private void RelaxFootpaths(RaptorState state)
    {
        // Zlepšení z uvolnění se přidávají na konec Marked; procházíme jen původní část.
        int count = state.Marked.Count;

        for (int index = 0; index < count; index++)
        {
            int stop = state.Marked[index];
            Footpath[] walks = _walk[stop];

            if (walks.Length == 0)
                continue;

            RaptorLabel? parent = state.Labels[stop];

            if (parent == null)
                continue;

            foreach (Footpath footpath in walks)
            {
                int arrival = parent.Arrival + footpath.Seconds;

                RaptorLeg leg = new RaptorLeg(
                    RaptorLegType.Walk,
                    stop,
                    footpath.To,
                    parent.Arrival,
                    arrival);

                Improve(
                    state,
                    footpath.To,
                    arrival,
                    new RaptorLabel(arrival, parent.Rides, parent, leg));
            }
        }
    }

    private static void Improve(RaptorState state, int stop, int arrival, RaptorLabel label)
    {
        if (arrival >= state.Best[stop] || arrival >= state.TargetBest)
            return;

        state.Best[stop] = arrival;
        state.Labels[stop] = label;

        if (state.IsTarget[stop])
        {
            state.TargetBest = arrival;

            if (label.Rides >= 0 && label.Rides < state.TargetByRide.Length)
                state.TargetByRide[label.Rides] = label;
        }

        if (!state.IsMarked[stop])
        {
            state.IsMarked[stop] = true;
            state.Marked.Add(stop);
        }
    }

    private static IReadOnlyList<RaptorJourney> BuildResult(RaptorState state, int depTime)
    {
        List<RaptorJourney> result = new List<RaptorJourney>();

        foreach (RaptorLabel? label in state.TargetByRide)
        {
            if (label != null)
                result.Add(Reconstruct(label, depTime));
        }

        result.Sort(CompareJourneysByArrival);

        return result;
    }

    private static int CompareJourneysByArrival(RaptorJourney a, RaptorJourney b)
    {
        int result = a.Arrival.CompareTo(b.Arrival);

        if (result != 0)
            return result;

        return a.Transfers.CompareTo(b.Transfers);
    }

    private static RaptorJourney Reconstruct(RaptorLabel target, int depTime)
    {
        List<RaptorLeg> legs = new List<RaptorLeg>();

        for (RaptorLabel? label = target; label != null; label = label.Parent)
        {
            if (label.Leg != null)
                legs.Add(label.Leg);
        }

        legs.Reverse();

        int departure = depTime;
        int firstRide = -1;

        for (int i = 0; i < legs.Count; i++)
        {
            if (legs[i].Type == RaptorLegType.Ride)
            {
                firstRide = i;
                break;
            }
        }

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

        int transfers = target.Rides - 1;

        if (transfers < 0)
            transfers = 0;

        return new RaptorJourney(transfers, departure, target.Arrival, legs);
    }

    private static RaptorTrip? EarliestTrip(RaptorRoute route, int position, int time)
    {
        int low = 0;
        int high = route.Trips.Length;

        while (low < high)
        {
            int middle = (low + high) / 2;

            if (route.Trips[middle].Dep[position] >= time)
                high = middle;
            else
                low = middle + 1;
        }

        if (low < route.Trips.Length)
            return route.Trips[low];

        return null;
    }

    // Nejkratší pěší vzdálenosti (Dijkstra) pro všechny zastávky; počítá se jednou pro den.
    private static Footpath[][] BuildWalkClosure(Timetable timetable, int maxSeconds)
    {
        Footpath[][] closure = new Footpath[timetable.StopCount][];
        Dictionary<int, int> distances = new Dictionary<int, int>();
        PriorityQueue<int, int> queue = new PriorityQueue<int, int>();

        for (int source = 0; source < timetable.StopCount; source++)
        {
            if (timetable.Footpaths[source].Length == 0)
            {
                closure[source] = new Footpath[0];
                continue;
            }

            distances.Clear();
            queue.Clear();
            distances[source] = 0;
            queue.Enqueue(source, 0);

            while (queue.TryDequeue(out int stop, out int seconds))
            {
                // Ve frontě může být i starší, už neplatný záznam.
                if (distances[stop] != seconds)
                    continue;

                foreach (Footpath footpath in timetable.Footpaths[stop])
                {
                    if (footpath.Seconds < 0 ||
                        footpath.To < 0 ||
                        footpath.To >= timetable.StopCount)
                    {
                        continue;
                    }

                    int next = seconds + footpath.Seconds;

                    if (next > maxSeconds)
                        continue;

                    if (distances.ContainsKey(footpath.To) && distances[footpath.To] <= next)
                        continue;

                    distances[footpath.To] = next;
                    queue.Enqueue(footpath.To, next);
                }
            }

            // Dictionary si pamatuje pořadí, v jakém byly zastávky nalezeny.
            // Na tomto pořadí závisí i pořadí zlepšování v algoritmu.
            List<Footpath> result = new List<Footpath>();

            foreach (KeyValuePair<int, int> pair in distances)
            {
                if (pair.Key != source)
                    result.Add(new Footpath(pair.Key, pair.Value));
            }

            closure[source] = result.ToArray();
        }

        return closure;
    }
}
