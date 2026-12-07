using Fourway.Import.Sources.Jdf.Normalization;
using Fourway.Import.Sources.Jdf.Parsing;

namespace Fourway.Import.Validation;

public static class JdfPackageValidator
{
    public static void Validate(JdfPackage package)
    {
        EnsureUnique(package.Zastavky.Select(x => x.CisloZastavky), "číslo zastávky");
        EnsureUnique(package.Zaslinky.Select(x => x.TarifniCislo), "tarifní pořadí zastávky");
        EnsureUnique(package.Spoje.Select(x => x.CisloSpoje), "číslo spoje");

        JdfNormalizer.NormalizeRoute(package.Linky[0]);
        foreach (var trip in package.Spoje)
        {
            JdfNormalizer.NormalizeTripFeatures(trip);
        }

        var hradecStopNames = JdfNormalizer.IsHradecKralovePackage(package);
        foreach (var stop in package.Zastavky)
        {
            JdfNormalizer.NormalizeStop(stop, hradecStopNames);
        }

        foreach (var stopTime in package.Zasspoje)
        {
            JdfNormalizer.ParseTime(stopTime.CasPrijezduMinRaw);
            JdfNormalizer.ParseTime(stopTime.CasOdjezduMinRaw);
            JdfNormalizer.ParseTime(stopTime.CasPrijezduMaxRaw);
            JdfNormalizer.ParseTime(stopTime.CasOdjezduMaxRaw);
        }
    }

    private static void EnsureUnique(IEnumerable<int> values, string valueName)
    {
        var duplicate = values
            .GroupBy(value => value)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
        {
            throw new InvalidDataException(
                $"JDF balíček obsahuje duplicitní {valueName} '{duplicate.Key}'.");
        }
    }
}
