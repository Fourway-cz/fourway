using Fourway.Core.Models;

namespace Fourway.Core.Services;


// Vyhledává spojení mezi dvěma zastávkami.

public interface IJourneySearchService
{
 
    /* Najde spojení z "fromStop" do "toStop",
     která odjíždějí nejdříve v "departureTime". */

    //"fromStop" => Načtená doménová instance výchozí zastávky.
    // "toStop" => Načtená doménová instance cílové zastávky.
    // "departureTime">Nejranější žádaný čas odjezdu.
    // "limit">Maximální počet vrácených spojení.
    // "ct">Token zrušení.
    // Seřazené spojení od nejdřívějšího odjezdu, nejvýše "limit" kusů.
    Task<IReadOnlyCollection<Journey>> SearchAsync(
        Stop fromStop,
        Stop toStop,
        DateTime departureTime,
        int limit,
        CancellationToken ct = default);
}
