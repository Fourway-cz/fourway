using Fourway.Core.Services.RaptorJourneySearch;

namespace Fourway.Core.Services;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddJourneyServices(this IServiceCollection services)
    {
        services.AddScoped<IJourneySearchService, SimpleJourneySearchService>();
        services.AddScoped<IDepartureService, SimpleDepartureService>();
        services.AddScoped<ITripRouteService, TripRouteService>();
        services.AddRaptorJourneySearch();
        return services;
    }


    // Registruje RAPTOR vyhledávání a jeho databázový zdroj dat.

    /* RAPTOR je registrovaný jako poslední implementace"IJourneySearchService",
     takže při vložení rozhraní se použije "EfRaptorDataSource" */

    public static IServiceCollection AddRaptorJourneySearch(this IServiceCollection services)
    {
        services.AddSingleton<IRaptorDataSource, EfRaptorDataSource>();
        services.AddSingleton<IJourneySearchService, RaptorJourneySearchService>();
        return services;
    }
}
