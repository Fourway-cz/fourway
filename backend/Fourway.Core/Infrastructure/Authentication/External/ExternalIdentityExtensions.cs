namespace Fourway.Core.Infrastructure.Authentication.External;

public static class ExternalIdentityExtensions
{
    public static IServiceCollection AddExternalIdentityServices(
        this IServiceCollection services)
    {
        services.AddScoped<ExternalIdentityService>();
        return services;
    }
}
