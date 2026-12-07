using NpgsqlTypes;

namespace Fourway.Core.Models;

/// <summary>
/// Typ linky podle pole <c>TypLinky</c> v souboru <c>Linky.txt</c>.
/// </summary>
/// <remarks>
/// Mapování odpovídá specifikaci JDF 1.9–1.11. Starší JDF 1.8 používala
/// částečně jiné kódy (<c>M</c> = mezinárodní, <c>W</c> = vnitrookresní),
/// které se mapují na nejbližší ekvivalent.
/// </remarks>
public enum RouteLineType
{
    /// <summary>
    /// Městská linka (JDF kód <c>A</c>).
    /// </summary>
    [PgName("A")]
    Urban,

    /// <summary>
    /// Městská linka s obsluhou příměstských oblastí (JDF kód <c>B</c>).
    /// </summary>
    [PgName("B")]
    UrbanSuburban,

    /// <summary>
    /// Vnitrostátní vnitrokrajská linka (JDF kód <c>V</c>; JDF 1.8 <c>V</c>/<c>W</c>).
    /// </summary>
    [PgName("V")]
    Regional,

    /// <summary>
    /// Vnitrostátní mezikrajská linka (JDF kód <c>Z</c>; JDF 1.8 <c>Z</c>).
    /// </summary>
    [PgName("Z")]
    InterRegional,

    /// <summary>
    /// Vnitrostátní dálková mezikrajská linka (JDF kód <c>D</c>).
    /// </summary>
    [PgName("D")]
    LongDistance,

    /// <summary>
    /// Mezinárodní linka (JDF 1.8 kód <c>M</c>; v JDF 1.9+ nahrazeny kódy <c>N</c>/<c>P</c>).
    /// </summary>
    [PgName("M")]
    International,

    /// <summary>
    /// Mezinárodní linka s vyloučenou vnitrostátní dopravou (JDF kód <c>N</c>).
    /// </summary>
    [PgName("N")]
    InternationalNoDomestic,

    /// <summary>
    /// Mezinárodní linka s povolenou vnitrostátní dopravou (JDF kód <c>P</c>).
    /// </summary>
    [PgName("P")]
    InternationalWithDomestic
}
