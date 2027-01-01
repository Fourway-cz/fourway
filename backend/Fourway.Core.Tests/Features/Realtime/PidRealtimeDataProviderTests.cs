using System.Net;
using Fourway.Core.Infrastructure.Realtime;
using Fourway.Core.Infrastructure.Realtime.Pid;
using Google.Protobuf;
using Microsoft.Extensions.Options;
using TransitRealtime;
using Xunit;

namespace Fourway.Core.Tests.Features.Realtime;

public sealed class PidRealtimeDataProviderTests
{
    [Fact]
    public async Task FetchAsyncMapsStandardAndOvapiVehicleFields()
    {
        var lastModified = new DateTimeOffset(2026, 12, 31, 11, 0, 0, TimeSpan.Zero);
        var feed = new FeedMessage
        {
            Header = new FeedHeader
            {
                GtfsRealtimeVersion = "2.0",
                Timestamp = 1_798_716_000
            }
        };
        var trip = new TripDescriptor
        {
            TripId = "trip-1",
            RouteId = "route-1",
            ScheduleRelationship = TripDescriptor.Types.ScheduleRelationship.Scheduled
        };
        trip.SetExtension(
            GtfsRealtimeOVapiExtensions.OvapiTripdescriptor,
            new OVapiTripDescriptor
            {
                TripShortName = "381",
                RealtimeTripId = "realtime-trip-1"
            });

        var vehiclePosition = new VehiclePosition
        {
            Trip = trip,
            Vehicle = new VehicleDescriptor
            {
                Id = "vehicle-1",
                Label = "1A2 3456"
            },
            Position = new Position
            {
                Latitude = 50.0755f,
                Longitude = 14.4378f,
                Bearing = 90,
                Speed = 12.5f
            },
            Timestamp = 1_798_715_990
        };
        vehiclePosition.SetExtension(
            GtfsRealtimeOVapiExtensions.OvapiVehiclePosition,
            new OVapiVehiclePosition { Delay = 120 });
        feed.Entity.Add(new FeedEntity { Id = "entity-1", Vehicle = vehiclePosition });
        feed.Entity.Add(new FeedEntity
        {
            Id = "deleted-entity",
            IsDeleted = true,
            Vehicle = new VehiclePosition
            {
                Position = new Position { Latitude = 50.1f, Longitude = 14.1f }
            }
        });

        var handler = new StubHttpMessageHandler(request =>
        {
            Assert.Equal("test-golemio-token", request.Headers.GetValues("X-Access-Token").Single());
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(feed.ToByteArray())
            };
            response.Content.Headers.LastModified = lastModified;
            return response;
        });
        var provider = new PidRealtimeDataProvider(
            new HttpClient(handler),
            Options.Create(new PidRealtimeOptions { AccessToken = "test-golemio-token" }));

        var result = await provider.FetchAsync(null, CancellationToken.None);

        var updated = Assert.IsType<RealtimeVehicleProviderUpdated>(result);
        var vehicle = Assert.Single(updated.Vehicles);
        Assert.Equal(lastModified, updated.LastModified);
        Assert.Equal("vehicle-1", vehicle.VehicleId);
        Assert.Equal("trip-1", vehicle.TripId);
        Assert.Equal("route-1", vehicle.RouteId);
        Assert.Equal("Scheduled", vehicle.ScheduleRelationship);
        Assert.Equal("381", vehicle.TripShortName);
        Assert.Equal("realtime-trip-1", vehicle.RealtimeTripId);
        Assert.Equal(120, vehicle.DelaySeconds);
        Assert.Equal(50.0755, vehicle.Latitude, 4);
        Assert.Equal(14.4378, vehicle.Longitude, 4);
    }

    [Fact]
    public async Task FetchAsyncRejectsDifferentialFeeds()
    {
        var feed = new FeedMessage
        {
            Header = new FeedHeader
            {
                GtfsRealtimeVersion = "2.0",
                Incrementality = FeedHeader.Types.Incrementality.Differential
            }
        };
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(feed.ToByteArray())
        });
        var provider = new PidRealtimeDataProvider(
            new HttpClient(handler),
            Options.Create(new PidRealtimeOptions { AccessToken = "test-golemio-token" }));

        await Assert.ThrowsAsync<InvalidDataException>(
            () => provider.FetchAsync(null, CancellationToken.None));
    }

    [Fact]
    public async Task FetchAsyncRejectsFeedWithoutHeader()
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(new FeedMessage().ToByteArray())
        });
        var provider = new PidRealtimeDataProvider(
            new HttpClient(handler),
            Options.Create(new PidRealtimeOptions { AccessToken = "test-golemio-token" }));

        await Assert.ThrowsAsync<InvalidDataException>(
            () => provider.FetchAsync(null, CancellationToken.None));
    }

    [Fact]
    public async Task FetchAsyncReturnsUnchangedForNotModifiedResponse()
    {
        var lastModified = new DateTimeOffset(2026, 12, 31, 11, 0, 0, TimeSpan.Zero);
        var handler = new StubHttpMessageHandler(request =>
        {
            Assert.Equal(lastModified, request.Headers.IfModifiedSince);
            var response = new HttpResponseMessage(HttpStatusCode.NotModified);
            response.Content.Headers.LastModified = lastModified;
            return response;
        });
        var provider = new PidRealtimeDataProvider(
            new HttpClient(handler),
            Options.Create(new PidRealtimeOptions { AccessToken = "test-golemio-token" }));

        var result = await provider.FetchAsync(lastModified, CancellationToken.None);

        Assert.Equal(lastModified, Assert.IsType<RealtimeVehicleProviderUnchanged>(result).LastModified);
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(responseFactory(request));
    }
}
