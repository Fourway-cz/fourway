using Fourway.Core.Models;
using NetTopologySuite.Geometries;
using Xunit;

namespace Fourway.Core.Tests.Domain;

public sealed class ModelTests
{
    private static readonly DateOnly Monday = new(2026, 1, 5);
    private static readonly DateOnly Tuesday = new(2026, 1, 6);
    private static readonly DateOnly Sunday = new(2026, 1, 11);
    private static readonly DateOnly NextMonday = new(2026, 1, 12);

    [Fact]
    public void ServicePatternIncludesOnlyConfiguredDaysWithinValidity()
    {
        var pattern = new ServicePattern(
            Guid.NewGuid(),
            monday: true,
            tuesday: false,
            wednesday: false,
            thursday: false,
            friday: true,
            saturday: false,
            sunday: false,
            validFrom: Monday,
            validTo: NextMonday.AddDays(4));

        Assert.True(pattern.Includes(Monday));
        Assert.False(pattern.Includes(Tuesday));
        Assert.True(pattern.Includes(Monday.AddDays(4)));
        Assert.False(pattern.Includes(Monday.AddDays(-1)));
        Assert.False(pattern.Includes(NextMonday.AddDays(5)));
    }

    [Fact]
    public void ServicePatternRequiresADayAndValidDateRange()
    {
        Assert.Throws<ArgumentException>(() => new ServicePattern(
            Guid.NewGuid(),
            false, false, false, false, false, false, false,
            Monday, Monday));
        Assert.Throws<ArgumentException>(() => new ServicePattern(
            Guid.NewGuid(),
            true, false, false, false, false, false, false,
            Monday, Monday.AddDays(-1)));
    }

    [Fact]
    public void ServicePatternUsesIsoWeekParityByDefault()
    {
        var odd = new ServicePattern(
            Guid.NewGuid(),
            true, false, false, false, false, false, false,
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 12, 31),
            WeekParity.Odd);
        var even = new ServicePattern(
            Guid.NewGuid(),
            true, false, false, false, false, false, false,
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 12, 31),
            WeekParity.Even);

        Assert.True(odd.Includes(new DateOnly(2026, 1, 12)));
        Assert.False(odd.Includes(Monday));
        Assert.True(even.Includes(Monday));
        Assert.False(even.Includes(new DateOnly(2026, 1, 12)));
    }

    [Fact]
    public void ServicePatternAnchorUsesCalendarWeeks()
    {
        // Kotva je středa 7. 1. 2026; celý týden pondělí 5. 1. - neděle 11. 1. je lichý.
        var pattern = new ServicePattern(
            Guid.NewGuid(),
            true, true, true, true, true, true, true,
            new DateOnly(2025, 12, 29),
            new DateOnly(2026, 2, 1),
            WeekParity.Odd,
            parityAnchor: new DateOnly(2026, 1, 7));

        Assert.False(pattern.Includes(Monday.AddDays(-7)));
        Assert.True(pattern.Includes(Monday));
        Assert.True(pattern.Includes(new DateOnly(2026, 1, 7)));
        Assert.True(pattern.Includes(Sunday));
        Assert.False(pattern.Includes(NextMonday));
        Assert.True(pattern.Includes(NextMonday.AddDays(7)));
    }

    [Fact]
    public void ServiceExceptionsOverridePatterns()
    {
        var service = new Service();
        service.AddPattern(
            monday: true,
            tuesday: false,
            wednesday: false,
            thursday: false,
            friday: false,
            saturday: false,
            sunday: false,
            validFrom: new DateOnly(2026, 1, 1),
            validTo: new DateOnly(2026, 12, 31));

        Assert.True(service.IsActiveOn(Monday));
        Assert.False(service.IsActiveOn(Tuesday));

        service.AddException(Monday, ServiceExceptionType.DoesNotRun);
        service.AddException(Tuesday, ServiceExceptionType.Runs);

        Assert.False(service.IsActiveOn(Monday));
        Assert.True(service.IsActiveOn(Tuesday));
        Assert.Throws<InvalidOperationException>(
            () => service.AddException(Monday, ServiceExceptionType.Runs));
    }

    [Fact]
    public void ServiceRuleHashIsDeterministicAndCoversExceptions()
    {
        var first = new Service();
        first.AddPattern(true, false, false, false, false, false, false, Monday, Monday.AddDays(90));
        first.AddPattern(false, true, false, false, false, false, false, Monday, Monday.AddDays(90));
        first.AddException(Tuesday, ServiceExceptionType.DoesNotRun);

        var second = new Service();
        second.AddPattern(false, true, false, false, false, false, false, Monday, Monday.AddDays(90));
        second.AddPattern(true, false, false, false, false, false, false, Monday, Monday.AddDays(90));
        second.AddException(Tuesday, ServiceExceptionType.DoesNotRun);

        Assert.Equal(first.RuleHash, second.RuleHash);
        Assert.Equal(64, first.RuleHash.Length);
        Assert.NotEqual(first.Id, second.Id);

        second.AddException(NextMonday, ServiceExceptionType.Runs);
        Assert.NotEqual(first.RuleHash, second.RuleHash);

        var empty = new Service();
        Assert.Equal(string.Empty, empty.RuleHash);
        Assert.Throws<InvalidOperationException>(empty.EnsureHasPatterns);
        empty.AddPattern(true, false, false, false, false, false, false, Monday, Monday);
        empty.EnsureHasPatterns();
    }

    [Fact]
    public void RouteValidityIsInclusiveAndSupportsOpenEnd()
    {
        var route = new Route(
            "  L123  ",
            0,
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 1, 31),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "  Linka 1  ",
            RouteLineType.Regional,
            VehicleMode.Bus,
            publicNumber: "  42  ");

        Assert.Equal("L123", route.LicenseNumber);
        Assert.Equal("Linka 1", route.Name);
        Assert.Equal("42", route.PublicNumber);
        Assert.True(route.IsValidOn(new DateOnly(2026, 1, 1)));
        Assert.True(route.IsValidOn(new DateOnly(2026, 1, 31)));
        Assert.False(route.IsValidOn(new DateOnly(2025, 12, 31)));
        Assert.False(route.IsValidOn(new DateOnly(2026, 2, 1)));

        route.ChangeValidity(new DateOnly(2026, 2, 1), null);
        Assert.True(route.IsValidOn(new DateOnly(2099, 1, 1)));
        Assert.False(route.IsValidOn(new DateOnly(2026, 1, 31)));

        route.SetGtfsRouteType(3);
        Assert.Equal((short)3, route.GtfsRouteType);
        Assert.Throws<ArgumentOutOfRangeException>(() => route.SetGtfsRouteType(-1));
        route.SetGtfsRouteType(null);
        Assert.Null(route.GtfsRouteType);
    }

    [Fact]
    public void RouteRejectsInvalidValues()
    {
        Route Create(
            string licenseNumber = "L1",
            short variant = 0,
            DateOnly? validFrom = null,
            DateOnly? validTo = null,
            string name = "Linka",
            string? publicNumber = null,
            DateOnly? licenseValidFrom = null,
            DateOnly? licenseValidTo = null) =>
            new(
                licenseNumber,
                variant,
                validFrom ?? Monday,
                validTo,
                Guid.NewGuid(),
                Guid.NewGuid(),
                name,
                RouteLineType.Regional,
                VehicleMode.Bus,
                publicNumber: publicNumber,
                licenseValidFrom: licenseValidFrom,
                licenseValidTo: licenseValidTo);

        Assert.Throws<ArgumentException>(() => Create(licenseNumber: " "));
        Assert.Throws<ArgumentException>(() => Create(licenseNumber: new string('x', 11)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Create(variant: -1));
        Assert.Throws<ArgumentException>(() => Create(validFrom: Monday, validTo: Monday.AddDays(-1)));
        Assert.Throws<ArgumentException>(() => Create(name: " "));
        Assert.Throws<ArgumentException>(() => Create(name: new string('x', 301)));
        Assert.Throws<ArgumentException>(() => Create(publicNumber: new string('x', 21)));
        Assert.Throws<ArgumentException>(
            () => Create(licenseValidFrom: Monday, licenseValidTo: Monday.AddDays(-1)));
    }

    [Fact]
    public void StopDisplayNameSkipsDuplicateMunicipalityPart()
    {
        var stop = new Stop("  Praha  ", "praha", "  aut.st.  ", "ab", "cz");

        Assert.Equal("Praha", stop.Municipality);
        Assert.Equal("aut.st.", stop.LocalityDetail);
        Assert.Equal("AB", stop.DistrictCode);
        Assert.Equal("CZ", stop.CountryCode);
        Assert.Equal("Praha, aut.st.", stop.DisplayName);

        var differentPart = new Stop("Praha", "Karlín", null, "AB", "CZ");
        Assert.Equal("Praha, Karlín", differentPart.DisplayName);

        stop.Rename("Brno", "Brno", "nádraží", "bm", "cz");
        Assert.Equal("Brno, nádraží", stop.DisplayName);
        Assert.Equal("BM", stop.DistrictCode);
    }

    [Fact]
    public void StopValidatesLocationAndFacilities()
    {
        var point = new Point(14.42, 50.08) { SRID = Stop.LocationSrid };
        var stop = new Stop(
            "Praha",
            null,
            null,
            "AB",
            "CZ",
            point,
            "manual",
            hasPlatform: true,
            wheelchairAccessible: true,
            hasShelter: true,
            hasInfoBoard: true,
            hasLighting: true);

        Assert.True(stop.HasLocation);
        Assert.Equal(50.08, stop.Location!.Y);
        Assert.Equal("manual", stop.LocationSource);
        Assert.True(stop.HasPlatform);
        Assert.True(stop.WheelchairAccessible);
        Assert.True(stop.HasShelter);
        Assert.True(stop.HasInfoBoard);
        Assert.True(stop.HasLighting);

        stop.SetLocation(null);
        Assert.False(stop.HasLocation);
        Assert.Null(stop.Location);

        Assert.Throws<ArgumentException>(
            () => stop.SetLocation(new Point(14.42, 50.08) { SRID = 0 }));
        Assert.Throws<ArgumentException>(
            () => stop.SetLocation(
                new GeometryFactory(new PrecisionModel(), Stop.LocationSrid).CreatePoint()));
        Assert.Throws<ArgumentException>(
            () => new Stop("Praha", null, null, "ABC", "CZ"));
    }

    [Fact]
    public void TripDirectionFollowsNumberParity()
    {
        var routeId = Guid.NewGuid();
        var serviceId = Guid.NewGuid();

        var odd = new Trip(routeId, 1, serviceId);
        var even = new Trip(routeId, 2, serviceId);

        Assert.Equal(TripDirection.Odd, odd.Direction);
        Assert.Equal(TripDirection.Even, even.Direction);
        Assert.Throws<ArgumentOutOfRangeException>(() => new Trip(routeId, 0, serviceId));

        odd.SetAccessibility(
            wheelchairAccessible: true,
            bikesAllowed: true,
            localTransportExcluded: true);
        Assert.True(odd.WheelchairAccessible);
        Assert.True(odd.BikesAllowed);
        Assert.True(odd.LocalTransportExcluded);
    }

    [Fact]
    public void StopTimeAllowsTimesPastMidnightAndValidatesBounds()
    {
        var tripId = Guid.NewGuid();
        var stopId = Guid.NewGuid();

        var stopTime = new StopTime(
            tripId,
            1,
            Guid.NewGuid(),
            stopId,
            arrivalTime: TimeSpan.FromHours(25),
            departureTime: TimeSpan.FromHours(25.5),
            arrivalTimeMax: TimeSpan.FromHours(25.25),
            departureTimeMax: TimeSpan.FromHours(26),
            platformCode: "  3  ");

        Assert.Equal(TimeSpan.FromHours(25), stopTime.ArrivalTime);
        Assert.Equal(TimeSpan.FromHours(25.5), stopTime.DepartureTime);
        Assert.Equal("3", stopTime.PlatformCode);
        Assert.True(stopTime.HasArrival);
        Assert.True(stopTime.HasDeparture);
        Assert.False(stopTime.IsPassThrough);

        var passing = new StopTime(
            tripId,
            2,
            Guid.NewGuid(),
            stopId,
            null,
            null,
            stopKind: StopKind.PassesThrough);
        Assert.True(passing.IsPassThrough);
        Assert.False(passing.HasArrival);
        Assert.False(passing.HasDeparture);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => new StopTime(tripId, 0, Guid.NewGuid(), stopId, null, TimeSpan.FromHours(1)));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new StopTime(tripId, 1, Guid.NewGuid(), stopId, null, TimeSpan.FromHours(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new StopTime(tripId, 1, Guid.NewGuid(), stopId, null, TimeSpan.FromDays(7)));
        Assert.Throws<ArgumentException>(
            () => new StopTime(
                tripId,
                1,
                Guid.NewGuid(),
                stopId,
                TimeSpan.FromHours(10),
                null,
                arrivalTimeMax: TimeSpan.FromHours(9)));
        Assert.Throws<ArgumentException>(
            () => new StopTime(
                tripId,
                1,
                Guid.NewGuid(),
                stopId,
                null,
                TimeSpan.FromHours(10),
                departureTimeMax: TimeSpan.FromHours(9)));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new StopTime(
                tripId,
                1,
                Guid.NewGuid(),
                stopId,
                null,
                TimeSpan.FromHours(1),
                tariffKm: -1));
    }

    [Fact]
    public void JourneyValidatesLegsAndComputesTotals()
    {
        var from = new Stop("A", null, null, "AA", "CZ");
        var to = new Stop("B", null, null, "AA", "CZ");
        var route = CreateRoute();
        var service = CreateAlwaysActiveService();
        var trip = new Trip(route.Id, 1, service.Id);
        var fromTime = new DateTime(2026, 1, 5, 8, 0, 0);
        var toTime = new DateTime(2026, 1, 5, 8, 30, 0);

        var fromStopTime = new StopTime(
            trip.Id, 1, Guid.NewGuid(), from.Id, null, TimeSpan.FromHours(8));
        var toStopTime = new StopTime(
            trip.Id, 2, Guid.NewGuid(), to.Id, TimeSpan.FromHours(8.5), null);
        var stops = new[]
        {
            new LegStop(from, fromStopTime, null, fromTime),
            new LegStop(to, toStopTime, toTime, null)
        };
        var leg = new Leg(trip, route, [], from, to, stops, fromTime, toTime);

        var journey = new Journey(from, to, [leg]);

        Assert.Equal(fromTime, journey.DepartureTime);
        Assert.Equal(toTime, journey.ArrivalTime);
        Assert.Equal(TimeSpan.FromMinutes(30), journey.Duration);
        Assert.Same(leg, Assert.Single(journey.Legs));
        Assert.Equal(TimeSpan.FromMinutes(30), leg.Duration);

        Assert.Throws<ArgumentException>(() => new Journey(from, to, []));
        Assert.Throws<ArgumentException>(
            () => new Journey(to, to, [leg]));
        Assert.Throws<ArgumentException>(
            () => new Journey(from, from, [leg]));
        Assert.Throws<ArgumentException>(
            () => new Leg(trip, route, [], from, to, [], fromTime, toTime));
        Assert.Throws<ArgumentException>(
            () => new Leg(trip, route, [], from, to, stops, toTime, fromTime));
        Assert.Throws<ArgumentException>(
            () => new Leg(trip, route, [], from, to, stops, fromTime, fromTime));
        Assert.Throws<ArgumentException>(
            () => new LegStop(to, fromStopTime, null, fromTime));
        Assert.Throws<ArgumentException>(
            () => new LegStop(to, toStopTime, toTime, fromTime));
    }

    private static Route CreateRoute() => new(
        "L1",
        0,
        new DateOnly(2026, 1, 1),
        new DateOnly(2026, 12, 31),
        Guid.NewGuid(),
        Guid.NewGuid(),
        "Linka 1",
        RouteLineType.Regional,
        VehicleMode.Bus);

    private static Service CreateAlwaysActiveService()
    {
        var service = new Service();
        service.AddPattern(
            true, true, true, true, true, true, true,
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 12, 31));
        return service;
    }
}
