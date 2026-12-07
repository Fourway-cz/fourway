using System.Globalization;
using System.Text;

namespace Fourway.Import.Normalization;

/// <summary>
/// Parsuje názvy zastávek hromadné dopravy Hradce Králové do struktury
/// <c>Municipality – MunicipalityPart – LocalityDetail</c>.
/// </summary>
/// <remarks>
/// Některé zdroje (zejména JDF balíčky DPMHK) ukládají do pole s názvem obce
/// celý název zastávky (např. <c>"OD TESCO a ATRIUM"</c>). Parser zná prefixy
/// místních částí Hradce Králové a okolních obcí; zbytek názvu se ukládá jako
/// bližší určení (<c>LocalityDetail</c>). Neznámé názvy se berou jako zastávky
/// ve městě Hradec Králové.
/// </remarks>
public static class StopNameParser
{
    /// <summary>Výchozí obec pro nerozpoznané názvy zastávek DPMHK.</summary>
    public const string HradecKralove = "Hradec Králové";

    /// <summary>Kód okresu Hradec Králové (SPZ).</summary>
    public const string HradecDistrictCode = "HK";

    /// <summary>Rozparsovaný název zastávky.</summary>
    /// <param name="Municipality">Název obce.</param>
    /// <param name="MunicipalityPart">Část obce / městská část, pokud je známa.</param>
    /// <param name="LocalityDetail">Bližší určení zastávky (zbytek názvu).</param>
    public readonly record struct ParsedStopName(
        string Municipality,
        string? MunicipalityPart,
        string? LocalityDetail);

    private sealed record PrefixEntry(string Key, string Municipality, string? Part);

    private sealed record NameOverride(
        string Key,
        string Municipality,
        string? Part,
        string? Detail);

    // Známé prefixy. Klíč se dopočítá normalizací (malá písmena, bez diakritiky),
    // proto se sem píší přirozené tvary včetně zkratek ("Slezské Př.").
    //
    // Důležité: části Hradce Králové musí mít Municipality = "Hradec Králové"
    // a Part = název části. Okolní samostatné obce naopak patří do Municipality.
    private static readonly PrefixEntry[] Prefixes =
    [
        // --- Samostatné obce v okolí Hradce Králové ---
        new("Běleč nad Orlicí", "Běleč nad Orlicí", null),
        new("Běleč", "Běleč nad Orlicí", null),
        new("Divec", "Divec", null),
        new("Lochenice", "Lochenice", null),
        new("Předměřice nad Labem", "Předměřice nad Labem", null),
        new("Předměřice", "Předměřice nad Labem", null),
        new("Stěžerky", "Stěžery", "Stěžerky"),
        new("Stěžírky", "Stěžery", "Stěžerky"),
        new("Stěžery", "Stěžery", null),
        new("Charbuzice", "Stěžery", "Charbuzice"),
        new("Vysoká nad Labem", "Vysoká nad Labem", null),
        new("Vysoká", "Vysoká nad Labem", null),

        // --- Městské části a lokality Hradce Králové ---
        new("Březhrad", HradecKralove, "Březhrad"),
        new("Chaloupky", HradecKralove, "Březhrad"),
        new("Kukleny", HradecKralove, "Kukleny"),
        new("Malšova Lhota", HradecKralove, "Malšova Lhota"),
        new("Malšovice", HradecKralove, "Malšovice"),
        new("MALŠ.", HradecKralove, "Malšovice"),
        new("Moravské Předměstí", HradecKralove, "Moravské Předměstí"),
        new("Nový Hradec Králové", HradecKralove, "Nový Hradec Králové"),
        new("Kluky", HradecKralove, "Nový Hradec Králové"),
        new("Piletice", HradecKralove, "Piletice"),
        new("Plačice", HradecKralove, "Plačice"),
        new("Plácky", HradecKralove, "Plácky"),
        new("Plotiště nad Labem", HradecKralove, "Plotiště"),
        new("Plotiště", HradecKralove, "Plotiště"),
        new("Pouchov", HradecKralove, "Pouchov"),
        new("Pražské Předměstí", HradecKralove, "Pražské Předměstí"),
        new("Roudnička", HradecKralove, "Roudnička"),
        new("Rusek", HradecKralove, "Rusek"),
        new("Slatina", HradecKralove, "Slatina"),
        new("Slezské Předměstí", HradecKralove, "Slezské Předměstí"),
        new("Slezské Př.", HradecKralove, "Slezské Předměstí"),
        new("Svinárky", HradecKralove, "Svinary"),
        new("Svinary", HradecKralove, "Svinary"),
        new("Svobodné Dvory", HradecKralove, "Svobodné Dvory"),
        new("Třebeš", HradecKralove, "Třebeš"),
        new("Věkoše", HradecKralove, "Věkoše"),
        new("Správčice", HradecKralove, "Věkoše"),
        new("Podzámčí", HradecKralove, "Podzámčí"),
        new("Nové Podzámčí", HradecKralove, "Podzámčí"),

        // --- Zastávky, jejichž název část města neuvozuje ---
        new("ČKD - Plotiště", HradecKralove, "Plotiště"),
        new("Industriální park Plotiště", HradecKralove, "Plotiště"),
        new("Základní škola Kukleny", HradecKralove, "Kukleny"),
        new("TESCO Březhrad", HradecKralove, "Březhrad"),
        new("MAKRO Březhrad", HradecKralove, "Březhrad"),
        new("Křižovatka Běleč", "Běleč nad Orlicí", null),
    ];

    // Přesné názvy, které nejdou rozložit prefixem: název sám je bližší
    // určení a část města se musí doplnit ručně. Slouží i k sesazení
    // zkratek, které se v různých zdrojích píší odlišně.
    private static readonly NameOverride[] Overrides =
    [
        new("Buzulucká", HradecKralove, "Slezské Předměstí", "Buzulucká"),
        new("Fakultní nemocnice", HradecKralove, null, "Fakultní nem."),
    ];

    private static readonly PrefixEntry[] SortedPrefixes = Prefixes
        .Select(p => new PrefixEntry(NormalizeForMatch(p.Key), p.Municipality, p.Part))
        .OrderByDescending(p => p.Key.Length)
        .ToArray();

    private static readonly Dictionary<string, NameOverride> OverridesByKey = Overrides
        .ToDictionary(o => NormalizeForMatch(o.Key), StringComparer.Ordinal);

    private static readonly string HradecKraloveKey = NormalizeForMatch(HradecKralove);

    /// <summary>
    /// Rozparsuje název zastávky DPMHK do trojice obec / část / lokace.
    /// Vždy vrací úspěch — nerozpoznané názvy se mapují na Hradec Králové
    /// s celým názvem jako <c>LocalityDetail</c>.
    /// </summary>
    public static ParsedStopName ParseHradecKralove(string rawName)
    {
        var name = CollapseWhitespace(rawName);
        var key = NormalizeForMatch(name);

        if (key.Length == 0 || key == HradecKraloveKey)
        {
            return new ParsedStopName(HradecKralove, null, null);
        }

        if (OverridesByKey.TryGetValue(key, out var nameOverride))
        {
            return new ParsedStopName(
                nameOverride.Municipality,
                nameOverride.Part,
                nameOverride.Detail);
        }

        foreach (var prefix in SortedPrefixes)
        {
            if (!key.StartsWith(prefix.Key, StringComparison.Ordinal))
            {
                continue;
            }

            if (prefix.Key.Length < key.Length && !IsBoundary(key[prefix.Key.Length]))
            {
                continue;
            }

            var remainder = CleanDetail(name[prefix.Key.Length..]);
            return new ParsedStopName(
                prefix.Municipality,
                prefix.Part,
                remainder.Length == 0 ? null : remainder);
        }

        return new ParsedStopName(HradecKralove, null, name);
    }

    /// <summary>
    /// Zkusí rozparsovat název pouze tehdy, když jde o známý prefix
    /// (obec nebo část Hradce Králové). Uvnitř Hradce Králové bez prefixu
    /// vrací <see langword="false"/>, aby caller mohl použít výchozí pravidlo.
    /// </summary>
    public static bool TryParseKnownPrefix(string rawName, out ParsedStopName result)
    {
        var name = CollapseWhitespace(rawName);
        var key = NormalizeForMatch(name);

        result = default;
        if (key.Length == 0)
        {
            return false;
        }

        if (OverridesByKey.TryGetValue(key, out var nameOverride))
        {
            result = new ParsedStopName(
                nameOverride.Municipality,
                nameOverride.Part,
                nameOverride.Detail);
            return true;
        }

        foreach (var prefix in SortedPrefixes)
        {
            if (!key.StartsWith(prefix.Key, StringComparison.Ordinal))
            {
                continue;
            }

            if (prefix.Key.Length < key.Length && !IsBoundary(key[prefix.Key.Length]))
            {
                continue;
            }

            var detail = CleanDetail(name[prefix.Key.Length..]);
            result = new ParsedStopName(
                prefix.Municipality,
                prefix.Part,
                detail.Length == 0 ? null : detail);
            return true;
        }

        return false;
    }

    private static bool IsBoundary(char c) =>
        c is ' ' or '-' or '–' or '—' or ',' or ';' or '.' or '(' or '/' or '\'';

    private static string CleanDetail(string remainder)
    {
        var detail = remainder.AsSpan().TrimStart();
        while (detail.Length > 0 && IsBoundary(detail[0]))
        {
            detail = detail[1..].TrimStart();
        }

        var result = detail.TrimEnd().ToString();
        while (result.Length > 0 && IsBoundary(result[^1]))
        {
            result = result[..^1].TrimEnd();
        }

        return CollapseWhitespace(result);
    }

    private static string CollapseWhitespace(string value)
    {
        var builder = new StringBuilder(value.Length);
        var pendingSpace = false;
        foreach (var c in value.Trim())
        {
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(c);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Normalizuje text pro porovnávání: malá písmena, bez diakritiky,
    /// zkolabované bílé znaky. Zachovává interpunkci a délku znaků,
    /// takže indexy v normalizovaném i původním textu si odpovídají.
    /// </summary>
    private static string NormalizeForMatch(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var pendingSpace = false;

        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            var lower = char.ToLowerInvariant(c);
            if (char.IsWhiteSpace(lower))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(lower);
        }

        return builder.ToString();
    }
}
