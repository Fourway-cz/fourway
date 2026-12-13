using System.Text;

namespace Fourway.Core.Services;

// Ze spojů se stejným vzorem zastávek staví trasy, které se vzájemně nepředjíždějí.
internal sealed class TimetableBuilder
{
    private readonly int _stopCount;
    private readonly Dictionary<string, TimetablePattern> _patterns =
        new Dictionary<string, TimetablePattern>();
    private readonly List<Footpath>[] _footpaths;
    private readonly int[] _transferSeconds;

    public TimetableBuilder(int stopCount)
    {
        _stopCount = stopCount;

        _footpaths = new List<Footpath>[stopCount];
        for (int i = 0; i < stopCount; i++)
            _footpaths[i] = new List<Footpath>();

        // -1 znamená "použij výchozí hodnotu z RaptorOptions".
        _transferSeconds = new int[stopCount];

        for (int i = 0; i < stopCount; i++)
            _transferSeconds[i] = -1;
    }

    // Jednosměrné; obousměrný přestup znamená zavolat dvakrát.
    public void AddFootpath(int fromStop, int toStop, int seconds)
    {
        if (fromStop < 0 || fromStop >= _stopCount || toStop < 0 || toStop >= _stopCount)
            throw new ArgumentException("Neplatný přestup " + fromStop + " -> " + toStop + ".");

        if (seconds < 0)
            throw new ArgumentOutOfRangeException(nameof(seconds));

        if (fromStop != toStop)
            _footpaths[fromStop].Add(new Footpath(toStop, seconds));
    }

    public void SetTransferSeconds(int stop, int seconds)
    {
        if (stop < 0 || stop >= _stopCount)
            throw new ArgumentOutOfRangeException(nameof(stop));

        if (seconds < 0)
            throw new ArgumentOutOfRangeException(nameof(seconds));

        _transferSeconds[stop] = seconds;
    }

    public void AddTrip(
        int tripId,
        int[] stops,
        int[] arrivals,
        int[] departures,
        bool[]? canBoard = null,
        bool[]? canAlight = null)
    {
        int stopCount = stops.Length;

        if (stopCount < 2)
            throw new ArgumentException("Spoj " + tripId + ": méně než 2 zastávky.");

        if (arrivals.Length != stopCount || departures.Length != stopCount)
            throw new ArgumentException("Spoj " + tripId + ": délky polí nesedí.");

        if (canBoard != null && canBoard.Length != stopCount)
            throw new ArgumentException("Spoj " + tripId + ": canBoard má špatnou délku.");

        if (canAlight != null && canAlight.Length != stopCount)
            throw new ArgumentException("Spoj " + tripId + ": canAlight má špatnou délku.");

        for (int i = 0; i < stopCount; i++)
        {
            if (stops[i] < 0 || stops[i] >= _stopCount)
                throw new ArgumentException("Spoj " + tripId + ": neplatná zastávka " + stops[i] + ".");

            if (arrivals[i] > departures[i])
                throw new ArgumentException("Spoj " + tripId + ": příjezd je po odjezdu na pozici " + i + ".");

            if (i > 0 && departures[i - 1] > arrivals[i])
                throw new ArgumentException("Spoj " + tripId + ": čas jde zpět na pozici " + i + ".");
        }

        bool[] boardFlags;
        bool[] alightFlags;

        if (canBoard == null)
            boardFlags = CreateFilled(stopCount, true);
        else
            boardFlags = canBoard;

        if (canAlight == null)
            alightFlags = CreateFilled(stopCount, true);
        else
            alightFlags = canAlight;

        string key = CreatePatternKey(stops, boardFlags, alightFlags);

        if (!_patterns.ContainsKey(key))
        {
            TimetablePattern pattern = new TimetablePattern();
            pattern.Stops = Copy(stops);
            pattern.Board = Copy(boardFlags);
            pattern.Alight = Copy(alightFlags);
            _patterns.Add(key, pattern);
        }

        _patterns[key].Trips.Add(new RaptorTrip(tripId, arrivals, departures));
    }

    public Timetable Build()
    {
        List<RaptorRoute> routes = new List<RaptorRoute>();
        List<RouteAtStop>[] routesAtStop = new List<RouteAtStop>[_stopCount];

        for (int stop = 0; stop < _stopCount; stop++)
            routesAtStop[stop] = new List<RouteAtStop>();

        foreach (TimetablePattern pattern in _patterns.Values)
        {
            List<RaptorTrip> sorted = SortTrips(pattern.Trips);

            // Každá trasa v RAPTORu nesmí obsahovat spoje, které se předjíždějí.
            List<List<RaptorTrip>> buckets = new List<List<RaptorTrip>>();

            foreach (RaptorTrip trip in sorted)
            {
                List<RaptorTrip>? bucket = null;

                foreach (List<RaptorTrip> candidate in buckets)
                {
                    RaptorTrip last = candidate[candidate.Count - 1];

                    if (!Overtakes(last, trip))
                    {
                        bucket = candidate;
                        break;
                    }
                }

                if (bucket == null)
                {
                    bucket = new List<RaptorTrip>();
                    buckets.Add(bucket);
                }

                bucket.Add(trip);
            }

            foreach (List<RaptorTrip> bucket in buckets)
            {
                int routeId = routes.Count;

                routes.Add(new RaptorRoute(
                    pattern.Stops,
                    pattern.Board,
                    pattern.Alight,
                    bucket.ToArray()));

                for (int i = 0; i < pattern.Stops.Length - 1; i++)
                {
                    if (pattern.Board[i])
                        routesAtStop[pattern.Stops[i]].Add(new RouteAtStop(routeId, i));
                }
            }
        }

        Footpath[][] footpaths = new Footpath[_stopCount][];
        RouteAtStop[][] routesAtStopArray = new RouteAtStop[_stopCount][];

        for (int stop = 0; stop < _stopCount; stop++)
        {
            footpaths[stop] = _footpaths[stop].ToArray();
            routesAtStopArray[stop] = routesAtStop[stop].ToArray();
        }

        return new Timetable(
            _stopCount,
            routes.ToArray(),
            routesAtStopArray,
            footpaths,
            _transferSeconds);
    }

    // Stabilní řazení: spoje se stejným odjezdem a příjezdem zůstanou v původním pořadí.
    private static List<RaptorTrip> SortTrips(List<RaptorTrip> trips)
    {
        List<RaptorTrip> sorted = new List<RaptorTrip>();

        foreach (RaptorTrip trip in trips)
        {
            int index = sorted.Count;

            while (index > 0 && CompareTrips(sorted[index - 1], trip) > 0)
                index--;

            sorted.Insert(index, trip);
        }

        return sorted;
    }

    private static int CompareTrips(RaptorTrip a, RaptorTrip b)
    {
        int result = a.Dep[0].CompareTo(b.Dep[0]);

        if (result != 0)
            return result;

        return a.Arr[a.Arr.Length - 1].CompareTo(b.Arr[b.Arr.Length - 1]);
    }

    private static bool Overtakes(RaptorTrip previous, RaptorTrip next)
    {
        for (int i = 0; i < previous.Dep.Length; i++)
        {
            if (next.Dep[i] < previous.Dep[i] || next.Arr[i] < previous.Arr[i])
                return true;
        }

        return false;
    }

    private static bool[] CreateFilled(int length, bool value)
    {
        bool[] result = new bool[length];

        for (int i = 0; i < length; i++)
            result[i] = value;

        return result;
    }

    private static int[] Copy(int[] values)
    {
        int[] result = new int[values.Length];

        for (int i = 0; i < values.Length; i++)
            result[i] = values[i];

        return result;
    }

    private static bool[] Copy(bool[] values)
    {
        bool[] result = new bool[values.Length];

        for (int i = 0; i < values.Length; i++)
            result[i] = values[i];

        return result;
    }

    private static string CreatePatternKey(int[] stops, bool[] board, bool[] alight)
    {
        StringBuilder builder = new StringBuilder();

        for (int i = 0; i < stops.Length; i++)
        {
            if (i > 0)
                builder.Append(',');

            builder.Append(stops[i]);
        }

        builder.Append('|');
        AppendFlags(builder, board);
        builder.Append('|');
        AppendFlags(builder, alight);

        return builder.ToString();
    }

    private static void AppendFlags(StringBuilder builder, bool[] flags)
    {
        for (int i = 0; i < flags.Length; i++)
            builder.Append(flags[i] ? '1' : '0');
    }
}
