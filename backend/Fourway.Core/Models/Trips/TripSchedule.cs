namespace Fourway.Core.Models;

/// <summary>
/// Jeden spoj připravený pro vyhledávání v jízdním řádu.
/// </summary>
/// <remarks>
/// Nejedná se o databázovou entitu. Jde o projekci <see cref="Trip"/> a jeho
/// <see cref="StopTime"/> do tvaru, se kterým pracuje RAPTOR. Časy jsou
/// v sekundách od půlnoci provozního dne a mohou přesáhnout 24 hodin.
/// </remarks>
public sealed record TripSchedule(
    Trip Trip,
    Route Route,
    IReadOnlyList<RouteIdsInfo> IdsInfos,
    IReadOnlyList<StopTime> StopTimes,
    int[] ArrivalSeconds,
    int[] DepartureSeconds,
    bool[]? CanBoard = null,
    bool[]? CanAlight = null);
