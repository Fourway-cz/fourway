using Fourway.Core.Models;
using Fourway.Core.Services;
using Fourway.Core.Tests.Infrastructure;
using Xunit;

namespace Fourway.Core.Tests.Services;

public sealed class JourneySearchServiceTests
{
    [Fact]
    public async Task FindsDirectJourneyAndBuildsLegWithOrderedStops()
    {
        await using var db = await CoreTestDatabase.CreateAsync();
        var from = TestDataFactory.CreateStop("Praha");
        var middle = TestDataFactory.CreateStop("Kladno");
        var to = TestDataFactory.CreateStop("Slaný");
        var route = TestDataFactory.CreateRoute();
        var service = TestDataFactory.CreateService();
        var trip = TestDataFactory.CreateTrip(route, service);
        var idsInfo = TestDataFactory.CreateIdsInfo(route, "42", fullyIntegrated: true);
        var fromTime = TestDataFactory.CreateStopTime(
            trip, 1, from, null, TimeSpan.FromHours(8), platformCode: "1");
        var middleTime = TestDataFactory.CreateStopTime(
            trip, 2, middle, TimeSpan.FromHours(8.1), TimeSpan.FromHours(8.2));
        var toTime = TestDataFactory.CreateStopTime(
            trip, 3, to, TimeSpan.FromHours(8.5), null);

        db.Context.AddRange(from, middle, to, route, service, trip, idsInfo, fromTime, middleTime, toTime);
        await db.Context.SaveChangesAsync();

        var sut = new SimpleJourneySearchService(db.Context);
        var journeys = await sut.SearchAsync(
            from,
            to,
            new DateTime(2026, 1, 5, 7, 55, 0),
            limit: 10);

        var journey = Assert.Single(journeys);
        Assert.Equal(new DateTime(2026, 1, 5, 8, 0, 0), journey.DepartureTime);
        Assert.Equal(new DateTime(2026, 1, 5, 8, 30, 0), journey.ArrivalTime);
        Assert.Equal(TimeSpan.FromMinutes(30), journey.Duration);
        Assert.Same(from, journey.FromStop);
        Assert.Same(to, journey.ToStop);

        var leg = Assert.Single(journey.Legs);
        Assert.Same(trip, leg.Trip);
        Assert.Same(route, leg.Route);
        Assert.Equal(idsInfo.PublicNumber, Assert.Single(leg.IdsInfos).PublicNumber);
        Assert.Equal(new[] { 1, 2, 3 }, leg.Stops.Select(stop => stop.StopTime.StopSequence));
        Assert.Equal(new[] { from.Id, middle.Id, to.Id }, leg.Stops.Select(stop => stop.Stop.Id));
        Assert.Null(leg.Stops[0].ArrivalTime);
        Assert.Equal(new DateTime(2026, 1, 5, 8, 0, 0), leg.Stops[0].DepartureTime);
        Assert.Equal(new DateTime(2026, 1, 5, 8, 6, 0), leg.Stops[1].ArrivalTime);
        Assert.Equal(new DateTime(2026, 1, 5, 8, 12, 0), leg.Stops[1].DepartureTime);
        Assert.Equal(new DateTime(2026, 1, 5, 8, 30, 0), leg.Stops[2].ArrivalTime);
        Assert.Null(leg.Stops[2].DepartureTime);
    }

    [Fact]
    public async Task IgnoresTripsThatDoNotStopInBothStopsOrRunInOrder()
    {
        await using var db = await CoreTestDatabase.CreateAsync();
        var from = TestDataFactory.CreateStop("Praha");
        var to = TestDataFactory.CreateStop("Slaný");
        var route = TestDataFactory.CreateRoute();
        var service = TestDataFactory.CreateService();
        var passingTrip = TestDataFactory.CreateTrip(route, service, 1);
        var passingFrom = TestDataFactory.CreateStopTime(
            passingTrip, 1, from, null, TimeSpan.FromHours(8), StopKind.PassesThrough);
        var passingTo = TestDataFactory.CreateStopTime(
            passingTrip, 2, to, TimeSpan.FromHours(8.5), null);
        var passingToTrip = TestDataFactory.CreateTrip(route, service, 3);
        var normalFrom = TestDataFactory.CreateStopTime(
            passingToTrip, 1, from, null, TimeSpan.FromHours(9));
        var passingDestination = TestDataFactory.CreateStopTime(
            passingToTrip, 2, to, TimeSpan.FromHours(9.5), null, StopKind.PassesThrough);

        db.Context.AddRange(
            from, to, route, service, passingTrip, passingFrom, passingTo,
            passingToTrip, normalFrom, passingDestination);
        await db.Context.SaveChangesAsync();

        var sut = new SimpleJourneySearchService(db.Context);

        Assert.Empty(await sut.SearchAsync(
            from,
            to,
            new DateTime(2026, 1, 5, 7, 0, 0),
            limit: 10));
        Assert.Empty(await sut.SearchAsync(
            to,
            from,
            new DateTime(2026, 1, 5, 7, 0, 0),
            limit: 10));
        Assert.Empty(await sut.SearchAsync(
            from,
            from,
            new DateTime(2026, 1, 5, 7, 0, 0),
            limit: 10));
    }

    [Fact]
    public async Task RespectsServiceCalendarAndRouteValidity()
    {
        await using var db = await CoreTestDatabase.CreateAsync();
        var from = TestDataFactory.CreateStop("Praha");
        var to = TestDataFactory.CreateStop("Slaný");
        var route = TestDataFactory.CreateRoute(
            validFrom: new DateOnly(2026, 1, 1),
            validTo: new DateOnly(2026, 1, 11));
        var service = TestDataFactory.CreateService(monday: true);
        var trip = TestDataFactory.CreateTrip(route, service);
        var fromTime = TestDataFactory.CreateStopTime(
            trip, 1, from, null, TimeSpan.FromHours(8));
        var toTime = TestDataFactory.CreateStopTime(
            trip, 2, to, TimeSpan.FromHours(8.5), null);

        db.Context.AddRange(from, to, route, service, trip, fromTime, toTime);
        await db.Context.SaveChangesAsync();

        var sut = new SimpleJourneySearchService(db.Context);

        Assert.Single(await sut.SearchAsync(
            from,
            to,
            new DateTime(2026, 1, 5, 7, 0, 0),
            limit: 10));
        Assert.Empty(await sut.SearchAsync(
            from,
            to,
            new DateTime(2026, 1, 6, 7, 0, 0),
            limit: 10));
        Assert.Empty(await sut.SearchAsync(
            from,
            to,
            new DateTime(2026, 1, 12, 7, 0, 0),
            limit: 10));

        service.AddException(new DateOnly(2026, 1, 6), ServiceExceptionType.Runs);
        await db.Context.SaveChangesAsync();

        Assert.Single(await sut.SearchAsync(
            from,
            to,
            new DateTime(2026, 1, 6, 7, 0, 0),
            limit: 10));

        service.AddException(new DateOnly(2026, 1, 5), ServiceExceptionType.DoesNotRun);
        await db.Context.SaveChangesAsync();

        Assert.Empty(await sut.SearchAsync(
            from,
            to,
            new DateTime(2026, 1, 5, 7, 0, 0),
            limit: 10));
    }

    [Fact]
    public async Task UsesPreviousServiceDateForTimesPastMidnight()
    {
        await using var db = await CoreTestDatabase.CreateAsync();
        var from = TestDataFactory.CreateStop("Praha");
        var to = TestDataFactory.CreateStop("Slaný");
        var route = TestDataFactory.CreateRoute();
        var service = TestDataFactory.CreateService(monday: true);
        var trip = TestDataFactory.CreateTrip(route, service);
        var fromTime = TestDataFactory.CreateStopTime(
            trip, 1, from, null, TimeSpan.FromHours(25));
        var toTime = TestDataFactory.CreateStopTime(
            trip, 2, to, TimeSpan.FromHours(26), null);

        db.Context.AddRange(from, to, route, service, trip, fromTime, toTime);
        await db.Context.SaveChangesAsync();

        var sut = new SimpleJourneySearchService(db.Context);
        var journey = Assert.Single(await sut.SearchAsync(
            from,
            to,
            new DateTime(2026, 1, 6, 0, 30, 0),
            limit: 10));

        Assert.Equal(new DateTime(2026, 1, 6, 1, 0, 0), journey.DepartureTime);
        Assert.Equal(new DateTime(2026, 1, 6, 2, 0, 0), journey.ArrivalTime);

        Assert.Empty(await sut.SearchAsync(
            from,
            to,
            new DateTime(2026, 1, 6, 1, 30, 0),
            limit: 10));
    }

    [Fact]
    public async Task OrdersJourneysAndAppliesLimit()
    {
        await using var db = await CoreTestDatabase.CreateAsync();
        var from = TestDataFactory.CreateStop("Praha");
        var to = TestDataFactory.CreateStop("Slaný");
        var route = TestDataFactory.CreateRoute();
        var service = TestDataFactory.CreateService();
        var early = TestDataFactory.CreateTrip(route, service, 2);
        var late = TestDataFactory.CreateTrip(route, service, 1);
        var middle = TestDataFactory.CreateTrip(route, service, 3);

        db.Context.AddRange(
            from,
            to,
            route,
            service,
            early,
            TestDataFactory.CreateStopTime(early, 1, from, null, TimeSpan.FromHours(8)),
            TestDataFactory.CreateStopTime(early, 2, to, TimeSpan.FromHours(8.5), null),
            late,
            TestDataFactory.CreateStopTime(late, 1, from, null, TimeSpan.FromHours(10)),
            TestDataFactory.CreateStopTime(late, 2, to, TimeSpan.FromHours(10.5), null),
            middle,
            TestDataFactory.CreateStopTime(middle, 1, from, null, TimeSpan.FromHours(9)),
            TestDataFactory.CreateStopTime(middle, 2, to, TimeSpan.FromHours(9.5), null));
        await db.Context.SaveChangesAsync();

        var sut = new SimpleJourneySearchService(db.Context);
        var journeys = await sut.SearchAsync(
            from,
            to,
            new DateTime(2026, 1, 5, 7, 0, 0),
            limit: 2);

        Assert.Equal(
            new[]
            {
                new DateTime(2026, 1, 5, 8, 0, 0),
                new DateTime(2026, 1, 5, 9, 0, 0)
            },
            journeys.Select(journey => journey.DepartureTime));
    }
}
