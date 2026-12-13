namespace Fourway.Core.Services;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddJourneyServices(this IServiceCollection services)
    {
        services.AddScoped<IJourneySearchService, SimpleJourneySearchService>();
        services.AddScoped<IDepartureService, SimpleDepartureService>();
        services.AddRaptorJourneySearch();
        return services;
    }

    /// <summary>
    /// Registruje RAPTOR vyhledávání a jeho databázový zdroj dat.
    /// </summary>
    /// <remarks>
    /// RAPTOR je registrovaný jako poslední implementace <see cref="IJourneySearchService"/>,
    /// takže při vložení rozhraní se použije on. <see cref="EfRaptorDataSource"/>
    /// i služba jsou singletony, protože drží cachované jízdní řády.
    /// </remarks>
    public static IServiceCollection AddRaptorJourneySearch(this IServiceCollection services)
    {
        services.AddSingleton<IRaptorDataSource, EfRaptorDataSource>();
        services.AddSingleton<IJourneySearchService, RaptorJourneySearchService>();
        return services;
    }
}
