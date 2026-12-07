using Fourway.Core.Models;
using Fourway.Import.Normalization;
using Fourway.Import.Sources.Jdf.Parsing;
using Fourway.Import.Validation;

namespace Fourway.Import.Sources.Jdf.Normalization;

public sealed class JdfPackageNormalizer
{
    private readonly CalendarService _calendarService = new();

    public NormalizedImportPackage Normalize(JdfPackage package)
    {
        JdfPackageValidator.Validate(package);

        var hradecStopNames = JdfNormalizer.IsHradecKralovePackage(package);
        var route = JdfNormalizer.NormalizeRoute(package.Linky[0]) with
        {
            PublicNumber = JdfNormalizer.ResolvePublicNumber(package, package.Linky[0])
        };
        var agencies = package.Dopravci.Select(NormalizeAgency).ToList();
        if (agencies.All(agency => agency.SourceBranchNumber != route.AgencyBranchNumber))
        {
            agencies.Add(new NormalizedAgency(
                route.AgencyBranchNumber,
                route.AgencyIco,
                null,
                $"Dopravce linky {route.LicenseNumber}",
                AgencyLegalForm.LegalPerson,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null));
        }

        var routeStops = package.Zaslinky
            .OrderBy(x => x.TarifniCislo)
            .Select(stop => new NormalizedRouteStop(
                stop.TarifniCislo,
                stop.CisloZastavky,
                string.IsNullOrWhiteSpace(stop.TarifniPasmo)
                    ? []
                    : stop.TarifniPasmo.Split(
                        ',',
                        StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
                stop.PevneKody.Contains((int)FixedCode.RequestStop)))
            .ToArray();

        var calendarCodesByTrip = package.Caskody
            .GroupBy(code => code.CisloSpoje)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<RawCaskod>)group.ToList());

        var trips = package.Spoje.Select(rawTrip =>
        {
            calendarCodesByTrip.TryGetValue(rawTrip.CisloSpoje, out var calendarCodes);
            calendarCodes ??= [];

            var service = _calendarService.BuildService(
                rawTrip,
                calendarCodes,
                route.ValidFrom,
                route.ValidTo);

            var sourceStopTimes = package.Zasspoje
                .Where(stopTime => stopTime.CisloSpoje == rawTrip.CisloSpoje)
                .OrderBy(stopTime => stopTime.TarifniCislo)
                .ToArray();
            var skippedPassThroughStopTimes = sourceStopTimes.Count(stopTime =>
                stopTime.CasPrijezduMinRaw == "<" && stopTime.CasOdjezduMinRaw == "<");
            var stopTimes = sourceStopTimes
                .Where(stopTime => stopTime.CasPrijezduMinRaw != "<" || stopTime.CasOdjezduMinRaw != "<")
                .Select(stopTime => new NormalizedStopTime(
                    stopTime.TarifniCislo,
                    stopTime.CisloStanoviste,
                    JdfNormalizer.ParseTime(stopTime.CasPrijezduMinRaw),
                    JdfNormalizer.ParseTime(stopTime.CasOdjezduMinRaw),
                    JdfNormalizer.ParseTime(stopTime.CasPrijezduMaxRaw),
                    JdfNormalizer.ParseTime(stopTime.CasOdjezduMaxRaw),
                    stopTime.CasPrijezduMinRaw == "|" || stopTime.CasOdjezduMinRaw == "|"
                        ? StopKind.PassesThrough
                        : StopKind.Stops,
                    stopTime.PevneKody.Contains((int)FixedCode.RequestStop),
                    stopTime.PevneKody.Contains((int)FixedCode.BoardFront),
                    stopTime.TarifniKm,
                    stopTime.SkutecneKm))
                .ToArray();

            return new NormalizedTrip(
                rawTrip.CisloSpoje,
                service,
                JdfNormalizer.NormalizeTripFeatures(rawTrip),
                skippedPassThroughStopTimes,
                stopTimes);
        }).ToArray();

        return new NormalizedImportPackage(
            "JDF",
            package.ArchiveName,
            package.FileHash,
            package.Verze?.CisloVerze ?? "1.10",
            package.Verze?.DatumExportu,
            agencies,
            route,
            package.Zastavky
                .Select(stop => new NormalizedSourceStop(
                    stop.CisloZastavky,
                    JdfNormalizer.NormalizeStop(stop, hradecStopNames)))
                .ToArray(),
            routeStops,
            trips,
            package.LinExt
                .Select(info => new NormalizedRouteIdsInfo(
                    info.KodDopravy,
                    info.OznaceniLinky,
                    info.PriznakIntegrace))
                .ToArray(),
            package.Zasspoje.Count,
            AllowPublicRouteMatch: route.PublicNumber is not null);
    }

    private static NormalizedAgency NormalizeAgency(RawDopravce raw)
    {
        var legalForm = raw.DruhDopravce == 2
            ? AgencyLegalForm.NaturalPerson
            : AgencyLegalForm.LegalPerson;
        var personName = legalForm == AgencyLegalForm.NaturalPerson
            ? raw.JmenoFyzickeOsoby ?? raw.NazevDopravce
            : raw.JmenoFyzickeOsoby;

        return new NormalizedAgency(
            raw.CisloDopravce,
            raw.IcDopravce,
            raw.DicDopravce,
            raw.NazevDopravce,
            legalForm,
            personName,
            raw.SidloProvozovna,
            raw.TelefonPredvolba,
            raw.Telefon1,
            raw.Telefon2,
            raw.Fax,
            raw.Email,
            raw.Web);
    }
}
