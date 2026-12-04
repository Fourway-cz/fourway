using System.Text.RegularExpressions;
using Fourway.Core.Models;
using Fourway.Import.Normalization;
using Fourway.Import.Sources.Jdf.Parsing;

namespace Fourway.Import.Sources.Jdf.Normalization;

public static class JdfNormalizer
{
    private static readonly Regex DistrictSuffixRegex = new(
        @"\s*\[\s*([A-Za-z0-9]{2})\s*\]\s*$",
        RegexOptions.Compiled);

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

    public static NormalizedStop NormalizeStop(RawZastavka raw)
    {
        var municipality = NormalizeMunicipality(raw.NazevObce, out var districtFromName);
        var district = DeriveDistrict(raw.Okres);
        if (district == "--" && districtFromName is not null)
        {
            district = districtFromName;
        }

        return new NormalizedStop(
            municipality,
            raw.CastObce,
            raw.BlizsiUrceni,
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
        "V" => RouteLineType.Regional,
        "A" => RouteLineType.Urban,
        "D" => RouteLineType.LongDistance,
        "M" => RouteLineType.International,
        "Z" => RouteLineType.InternationalSpecial,
        "P" => RouteLineType.Suburban,
        "N" => RouteLineType.Special,
        _ => throw new InvalidDataException($"Nepodporovaný typ linky JDF: '{raw}'.")
    };

    private static VehicleMode ParseVehicleMode(string? raw) => raw?.Trim().ToUpperInvariant() switch
    {
        "A" => VehicleMode.Bus,
        "T" => VehicleMode.Trolleybus,
        "E" => VehicleMode.Tram,
        "V" => VehicleMode.Train,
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
