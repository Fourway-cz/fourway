using Fourway.Core.Models;
using Fourway.Core.Services;
using Fourway.Core.Tests.Infrastructure;
using Xunit;

namespace Fourway.Core.Tests.Services;

public sealed class DepartureServiceTests
{
    [Fact]
    public async Task ReturnsDeparturesWithDestinationAndIdsInfo()
    {
        await using var db = await CoreTestDatabase.CreateAsync();
        var from = TestDataFactory.CreateStop("Praha");
        var middle = TestDataFactory.CreateStop("Kladno");
        var terminus = TestDataFactory.CreateStop("Slaný");
        var route = TestDataFactory.CreateRoute();
        var service = TestDataFactory.CreateService();
        var firstTrip = TestDataFactory.CreateTrip(route, service, 101);
        var secondTrip = TestDataFactory.CreateTrip(route, service, 102);
        var idsInfo = TestDataFactory.CreateIdsInfo(route, "42", fullyIntegrated: true);

        db.Context.AddRange(
            from,
            middle,
            terminus,
            route,
            service,
            idsInfo,
            firstTrip,
            TestDataFactory.CreateStopTime(firstTrip, 1, from, null, TimeSpan.FromHours(8), platformCode: "2"),
            TestDataFactory.CreateStopTime(firstTrip, 2, middle, TimeSpan.FromHours(8.2), TimeSpan.FromHours(8.3)),
            TestDataFactory.CreateStopTime(firstTrip, 3, terminus, TimeSpan.FromHours(8.5), null),
            secondTrip,
            TestDataFactory.CreateStopTime(secondTrip, 1, from, null, TimeSpan.FromHours(9)),
            TestDataFactory.CreateStopTime(secondTrip, 2, terminus, TimeSpan.FromHours(9.5), null));
        await db.Context.SaveChangesAsync();

        var sut = new SimpleDepartureService(db.Context);
        var departures = (await sut.SearchAsync(
            from,
            new DateTime(2026, 1, 5, 7, 0, 0),
            limit: 10)).ToList();

        Assert.Equal(2, departures.Count);
        var first = departures[0];
        Assert.Equal(new DateTime(2026, 1, 5, 8, 0, 0), first.DepartureTime);
        Assert.Same(firstTrip, first.Trip);
        Assert.Same(route, first.Route);
        Assert.Equal(from.Id, first.StopTime.StopId);
        Assert.Equal("2", first.StopTime.PlatformCode);
        Assert.Same(terminus, first.Destination);
        Assert.Equal(idsInfo.PublicNumber, Assert.Single(first.IdsInfos).PublicNumber);

        var second = departures[1];
        Assert.Equal(new DateTime(2026, 1, 5, 9, 0, 0), second.DepartureTime);
        Assert.Same(secondTrip, second.Trip);
        Assert.Same(terminus, second.Destination);

        var later = await sut.SearchAsync(
            from,
            new DateTime(2026, 1, 5, 8, 30, 0),
            limit: 10);
        Assert.Equal(secondTrip.Id, Assert.Single(later).Trip.Id);

        var limited = await sut.SearchAsync(
            from,
            new DateTime(2026, 1, 5, 7, 0, 0),
            limit: 1);
        Assert.Equal(firstTrip.Id, Assert.Single(limited).Trip.Id);
    }

    [Fact]
    public async Task ExcludesPassThroughAndArrivalOnlyStopTimes()
    {
        await using var db = await CoreTestDatabase.CreateAsync();
        var from = TestDataFactory.CreateStop("Praha");
        var terminus = TestDataFactory.CreateStop("Slaný");
        var route = TestDataFactory.CreateRoute();
        var service = TestDataFactory.CreateService();
        var passingTrip = TestDataFactory.CreateTrip(route, service, 1);
        var arrivalOnlyTrip = TestDataFactory.CreateTrip(route, service, 3);

        db.Context.AddRange(
            from,
            terminus,
            route,
            service,
            passingTrip,
            TestDataFactory.CreateStopTime(
                passingTrip, 1, from, null, TimeSpan.FromHours(8), StopKind.PassesThrough),
            TestDataFactory.CreateStopTime(passingTrip, 2, terminus, TimeSpan.FromHours(8.5), null),
            arrivalOnlyTrip,
            TestDataFactory.CreateStopTime(arrivalOnlyTrip, 1, from, TimeSpan.FromHours(9), null),
            TestDataFactory.CreateStopTime(arrivalOnlyTrip, 2, terminus, TimeSpan.FromHours(9.5), null));
        await db.Context.SaveChangesAsync();

        var sut = new SimpleDepartureService(db.Context);

        Assert.Empty(await sut.SearchAsync(
            from,
            new DateTime(2026, 1, 5, 7, 0, 0),
            limit: 10));
    }

    [Fact]
    public async Task RespectsCalendarRouteValidityAndExceptions()
    {
        await using var db = await CoreTestDatabase.CreateAsync();
        var from = TestDataFactory.CreateStop("Praha");
        var terminus = TestDataFactory.CreateStop("Slaný");
        var route = TestDataFactory.CreateRoute(
            validFrom: new DateOnly(2026, 1, 1),
            validTo: new DateOnly(2026, 1, 5));
        var service = TestDataFactory.CreateService(monday: true);
        var trip = TestDataFactory.CreateTrip(route, service);
        db.Context.AddRange(
            from,
            terminus,
            route,
            service,
            trip,
            TestDataFactory.CreateStopTime(trip, 1, from, null, TimeSpan.FromHours(8)),
            TestDataFactory.CreateStopTime(trip, 2, terminus, TimeSpan.FromHours(8.5), null));
        await db.Context.SaveChangesAsync();

        var sut = new SimpleDepartureService(db.Context);

        Assert.Single(await sut.SearchAsync(
            from,
            new DateTime(2026, 1, 5, 7, 0, 0),
            limit: 10));
        Assert.Empty(await sut.SearchAsync(
            from,
            new DateTime(2026, 1, 6, 7, 0, 0),
            limit: 10));
        Assert.Empty(await sut.SearchAsync(
            from,
            new DateTime(2026, 1, 12, 7, 0, 0),
            limit: 10));

        service.AddException(new DateOnly(2026, 1, 5), ServiceExceptionType.DoesNotRun);
        await db.Context.SaveChangesAsync();

        Assert.Empty(await sut.SearchAsync(
            from,
            new DateTime(2026, 1, 5, 7, 0, 0),
            limit: 10));
    }

    [Fact]
    public async Task UsesPreviousServiceDateForTimesPastMidnight()
    {
        await using var db = await CoreTestDatabase.CreateAsync();
        var from = TestDataFactory.CreateStop("Praha");
        var terminus = TestDataFactory.CreateStop("Slaný");
        var route = TestDataFactory.CreateRoute();
        var service = TestDataFactory.CreateService(monday: true);
        var trip = TestDataFactory.CreateTrip(route, service);
        db.Context.AddRange(
            from,
            terminus,
            route,
            service,
            trip,
            TestDataFactory.CreateStopTime(trip, 1, from, null, TimeSpan.FromHours(25)),
            TestDataFactory.CreateStopTime(trip, 2, terminus, TimeSpan.FromHours(26), null));
        await db.Context.SaveChangesAsync();

        var sut = new SimpleDepartureService(db.Context);
        var departure = Assert.Single(await sut.SearchAsync(
            from,
            new DateTime(2026, 1, 6, 0, 30, 0),
            limit: 10));

        Assert.Equal(new DateTime(2026, 1, 6, 1, 0, 0), departure.DepartureTime);
        Assert.Same(terminus, departure.Destination);

        Assert.Empty(await sut.SearchAsync(
            from,
            new DateTime(2026, 1, 6, 1, 30, 0),
            limit: 10));
    }

    [Fact]
    public async Task OrdersByDepartureThenTripNumber()
    {
        await using var db = await CoreTestDatabase.CreateAsync();
        var from = TestDataFactory.CreateStop("Praha");
        var terminus = TestDataFactory.CreateStop("Slaný");
        var route = TestDataFactory.CreateRoute();
        var service = TestDataFactory.CreateService();
        var trip12 = TestDataFactory.CreateTrip(route, service, 12);
        var trip11 = TestDataFactory.CreateTrip(route, service, 11);
        var trip10 = TestDataFactory.CreateTrip(route, service, 10);

        db.Context.AddRange(
            from,
            terminus,
            route,
            service,
            trip12,
            TestDataFactory.CreateStopTime(trip12, 1, from, null, TimeSpan.FromHours(8)),
            TestDataFactory.CreateStopTime(trip12, 2, terminus, TimeSpan.FromHours(8.2), null),
            trip11,
            TestDataFactory.CreateStopTime(trip11, 1, from, null, TimeSpan.FromHours(8)),
            TestDataFactory.CreateStopTime(trip11, 2, terminus, TimeSpan.FromHours(8.3), null),
            trip10,
            TestDataFactory.CreateStopTime(trip10, 1, from, null, TimeSpan.FromHours(8)),
            TestDataFactory.CreateStopTime(trip10, 2, terminus, TimeSpan.FromHours(8.4), null));
        await db.Context.SaveChangesAsync();

        var sut = new SimpleDepartureService(db.Context);
        var departures = await sut.SearchAsync(
            from,
            new DateTime(2026, 1, 5, 7, 0, 0),
            limit: 2);

        Assert.Equal(new[] { 10, 11 }, departures.Select(departure => departure.Trip.TripNumber));
    }

    [Fact]
    public async Task ReturnsEmptyForUnservedStop()
    {
        await using var db = await CoreTestDatabase.CreateAsync();
        var from = TestDataFactory.CreateStop("Praha");
        var terminus = TestDataFactory.CreateStop("Slaný");
        var route = TestDataFactory.CreateRoute();
        var service = TestDataFactory.CreateService();
        var trip = TestDataFactory.CreateTrip(route, service);
        db.Context.AddRange(
            from,
            terminus,
            route,
            service,
            trip,
            TestDataFactory.CreateStopTime(trip, 1, from, null, TimeSpan.FromHours(8)),
            TestDataFactory.CreateStopTime(trip, 2, terminus, TimeSpan.FromHours(8.5), null));
        await db.Context.SaveChangesAsync();

        var sut = new SimpleDepartureService(db.Context);

        Assert.Empty(await sut.SearchAsync(
            terminus,
            new DateTime(2026, 1, 5, 7, 0, 0),
            limit: 10));
    }
}
