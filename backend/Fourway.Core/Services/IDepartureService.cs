using Fourway.Core.Models;

namespace Fourway.Core.Services;

// Vyhledává spoje odjíždějící ze zastávky.

public interface IDepartureService
{

    // Najde spoje, které ze zastávky <paramref name="stop"/> odjíždějí

    // "stop" => Načtená doménová instance zastávky.
    // "departureTime" => Nejranější žádaný čas odjezdu.
    // "limit" => Maximální počet vrácených odjezdů.
    // "ct" => Token zrušení.
    // Odjezdy seřazené od nejdřívějšího.
    Task<IReadOnlyCollection<Departure>> SearchAsync(
        Stop stop,
        DateTime departureTime,
        int limit,
        CancellationToken ct = default);
}
