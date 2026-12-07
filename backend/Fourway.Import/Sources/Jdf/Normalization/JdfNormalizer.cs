using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Fourway.Core.Models;
using Fourway.Import.Normalization;
using Fourway.Import.Sources.Jdf.Parsing;

namespace Fourway.Import.Sources.Jdf.Normalization;

public static class JdfNormalizer
{
    /// <summary>IČO Dopravního podniku města Hradce Králové.</summary>
    public const string DpmhkIco = "25267213";

    private static readonly Regex DistrictSuffixRegex = new(
        @"\s*\[\s*([A-Za-z0-9]{2})\s*\]\s*$",
        RegexOptions.Compiled);

    private static readonly Regex LineDesignationRegex = new(
        @"linka\s*:?\s*(?<number>[0-9]+[A-Za-zŠš]?)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static NormalizedRoute NormalizeRoute(RawLinka raw) =>
        new(
            raw.CisloLinky,
            raw.RozliseniLinky,
            raw.PlatnostOd,
            raw.PlatnostDo,
            raw.NazevLinky,
            ParseRouteLineType(raw.TypLinky),
            ParseVehicleMode(raw.DopravniProstredek),
            raw.JednosmernyProvoz,
            raw.CisloLicence,
            raw.PlatnostLicenceOd,
            raw.PlatnostLicenceDo,
            raw.SchvalujiciOrgan,
            raw.IcDopravce,
            raw.CisloDopravce);

    /// <summary>
    /// Zjišťuje, zda balíček patří dopravci MHD Hradce Králové, jehož
    /// <c>Zastavky.txt</c> uchovává v <c>NazevObce</c> celý název zastávky
    /// místo názvu obce.
    /// </summary>
    /// <remarks>
    /// Detekce je záměrně úzká: nesmí chytit regionální linky jiných dopravců,
    /// které jen projíždějí Hradcem Králové.
    /// </remarks>
    public static bool IsHradecKralovePackage(JdfPackage package) =>
        package.Dopravci.Any(d =>
            string.Equals(d.IcDopravce?.Trim(), DpmhkIco, StringComparison.Ordinal)) ||
        package.Linky.Any(l =>
            RemoveDiacritics(l.NazevLinky).StartsWith(
                "MHD HRADEC KRALOVE",
                StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Zjistí veřejné číslo linky. Primárně použije <c>LinExt.txt</c>,
    /// pro linky DPMHK bez tohoto souboru ho odvodí z názvu linky
    /// (např. <c>"MHD HRADEC KRÁLOVÉ linka: 9 ..."</c> → <c>"9"</c>).
    /// </summary>
    public static string? ResolvePublicNumber(JdfPackage package, RawLinka route)
    {
        var fromLinExt = package.LinExt
            .Where(info =>
                string.Equals(info.CisloLinky, route.CisloLinky, StringComparison.Ordinal) &&
                info.RozliseniLinky == route.RozliseniLinky &&
                !string.IsNullOrWhiteSpace(info.OznaceniLinky))
            .Select(info => info.OznaceniLinky.Trim())
            .FirstOrDefault();

        if (!string.IsNullOrWhiteSpace(fromLinExt))
        {
            return LimitLength(fromLinExt, Route.PublicNumberMaxLength);
        }

        if (!IsHradecKralovePackage(package))
        {
            return null;
        }

        var withoutDiacritics = RemoveDiacritics(route.NazevLinky);
        if (withoutDiacritics.Contains("vanocni trhy", StringComparison.OrdinalIgnoreCase))
        {
            return "VL";
        }

        var match = LineDesignationRegex.Match(route.NazevLinky);
        return match.Success
            ? LimitLength(match.Groups["number"].Value, Route.PublicNumberMaxLength)
            : null;
    }

    private static string LimitLength(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    private static string RemoveDiacritics(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (char.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    public static NormalizedStop NormalizeStop(RawZastavka raw, bool hradecStopNames = false)
    {
        var municipality = NormalizeMunicipality(raw.NazevObce, out var districtFromName);
        var district = DeriveDistrict(raw.Okres);
        if (district == "--" && districtFromName is not null)
        {
            district = districtFromName;
        }

        string? municipalityPart = raw.CastObce;
        string? localityDetail = raw.BlizsiUrceni;

        // Oprava JDF specifika DPMHK: v NazevObce je celý název zastávky
        // a CastObce/BlizsiUrceni jsou prázdné. Název rozparsujeme do
        // obce / části / lokality.
        if (hradecStopNames &&
            string.IsNullOrWhiteSpace(raw.CastObce) &&
            string.IsNullOrWhiteSpace(raw.BlizsiUrceni))
        {
            var parsed = StopNameParser.ParseHradecKralove(raw.NazevObce);
            municipality = parsed.Municipality;
            municipalityPart = parsed.MunicipalityPart;
            localityDetail = parsed.LocalityDetail;
            district = StopNameParser.HradecDistrictCode;
        }

        return new NormalizedStop(
            municipality,
            municipalityPart,
            localityDetail,
            district,
            NormalizeCountryCode(raw.Stat),
            raw.PevneKody.Contains(15),
            raw.PevneKody.Contains((int)FixedCode.WheelchairAccessible),
            raw.PevneKody.Contains(16),
            raw.PevneKody.Contains(17),
            raw.PevneKody.Contains(19));
    }

    public static NormalizedTripFeatures NormalizeTripFeatures(RawSpoj raw) =>
        new(
            WheelchairAccessible: raw.PevneKody.Contains((int)FixedCode.WheelchairAccessible),
            BikesAllowed: raw.PevneKody.Contains((int)FixedCode.BikesAllowed),
            LocalTransportExcluded: raw.PevneKody.Contains((int)FixedCode.LocalTransportExcluded));

    public static TimeSpan? ParseTime(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw is "<" or "|")
        {
            return null;
        }

        if (raw.Length >= 4 &&
            int.TryParse(raw.AsSpan(0, 2), out var hours) &&
            int.TryParse(raw.AsSpan(2, 2), out var minutes) &&
            hours is >= 0 and <= 48 &&
            minutes is >= 0 and <= 59)
        {
            return new TimeSpan(hours, minutes, 0);
        }

        throw new InvalidDataException($"Neplatný čas v JDF: '{raw}'.");
    }

    private static RouteLineType ParseRouteLineType(string? raw) => raw?.Trim().ToUpperInvariant() switch
    {
        "A" => RouteLineType.Urban,
        "B" => RouteLineType.UrbanSuburban,
        "V" => RouteLineType.Regional,
        // JDF 1.8: W = vnitrookresní, Z = meziokresní
        "W" => RouteLineType.Regional,
        "Z" => RouteLineType.InterRegional,
        "D" => RouteLineType.LongDistance,
        // JDF 1.8: M = mezinárodní; v JDF 1.9+ nahrazeno kódy N a P
        "M" => RouteLineType.International,
        "N" => RouteLineType.InternationalNoDomestic,
        "P" => RouteLineType.InternationalWithDomestic,
        _ => throw new InvalidDataException($"Nepodporovaný typ linky JDF: '{raw}'.")
    };

    private static VehicleMode ParseVehicleMode(string? raw) => raw?.Trim().ToUpperInvariant() switch
    {
        // Starší JDF (1.8/1.9) neměly pole Dopravní prostředek — bereme autobus jako default
        null or "" => VehicleMode.Bus,
        "A" => VehicleMode.Bus,
        "T" => VehicleMode.Trolleybus,
        "E" => VehicleMode.Tram,
        "V" => VehicleMode.Train,
        "M" => VehicleMode.Metro,
        "L" => VehicleMode.CableCar,
        "P" => VehicleMode.Ferry,
        _ => throw new InvalidDataException($"Nepodporovaný druh dopravního prostředku JDF: '{raw}'.")
    };

    private static string NormalizeMunicipality(string municipality, out string? districtFromName)
    {
        districtFromName = null;
        var trimmed = municipality.Trim();
        var match = DistrictSuffixRegex.Match(trimmed);
        if (match.Success)
        {
            districtFromName = match.Groups[1].Value.ToUpperInvariant();
            trimmed = trimmed[..match.Index].TrimEnd();
        }

        return string.IsNullOrWhiteSpace(trimmed) ? municipality : trimmed;
    }

    private static string DeriveDistrict(string? okres)
    {
        var district = (okres?.Length > 2 ? okres[..2] : okres)?.Trim().ToUpperInvariant();
        return string.IsNullOrWhiteSpace(district) ? "--" : district;
    }

    private static string NormalizeCountryCode(string? stat)
    {
        var code = stat?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(code))
        {
            return "CZ";
        }

        return code switch
        {
            "A" => "AT",
            "B" => "BE",
            "D" => "DE",
            "E" => "ES",
            "F" => "FR",
            "H" => "HU",
            "I" => "IT",
            "L" => "LU",
            "N" => "NO",
            "S" => "SE",
            "BIH" => "BA",
            "SLO" => "SI",
            "SRB" => "RS",
            _ when code.Length == 2 => code,
            _ => "XX"
        };
    }
}
