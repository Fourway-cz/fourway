using System.Net;
using Fourway.Core.Infrastructure.Realtime.Pid;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Fourway.Core.Infrastructure.Realtime;

public static class RealtimeVehicleServicesExtensions
{
    public static IServiceCollection AddRealtimeVehicleServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<PidRealtimeOptions>()
            .Bind(configuration.GetSection(PidRealtimeOptions.SectionName))
            .Validate(
                options => options.PollingIntervalSeconds >= PidRealtimeOptions.MinimumPollingIntervalSeconds
                    && options.PollingIntervalSeconds <= 3600,
                $"RealtimeData:Pid:PollingIntervalSeconds must be between {PidRealtimeOptions.MinimumPollingIntervalSeconds} and 3600.")
            .ValidateOnStart();

        var redisConnectionString = configuration.GetConnectionString("Redis");
        if (string.IsNullOrWhiteSpace(redisConnectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:Redis must be configured.");
        }

        services.AddSingleton<IConnectionMultiplexer>(
            _ => ConnectionMultiplexer.Connect(redisConnectionString));
        services.AddSingleton<IRealtimeVehicleSnapshotStore, RedisRealtimeVehicleSnapshotStore>();
        services.AddSingleton<RealtimeSnapshotNotifier>();
        services.AddHttpClient<IRealtimeVehicleDataProvider, PidRealtimeDataProvider>(
                client => client.Timeout = TimeSpan.FromSeconds(30))
            .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler
            {
                AutomaticDecompression = DecompressionMethods.All
            });
        services.AddHostedService<PidRealtimePollingService>();

        return services;
    }
}
