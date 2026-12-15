using System.Text.Json;
using System.Text.Json.Serialization;
using FastEndpoints;
using Fourway.Core.Features.Common;
using Fourway.Core.Infrastructure.Authentication;

namespace Fourway.Core.Infrastructure.Endpoints;

public static class EndpointExtensions
{
    public static IServiceCollection AddEndpointServices(this IServiceCollection services)
    {
        services.AddFastEndpoints();
        return services;
    }

    public static IApplicationBuilder UseEndpointPipeline(this IApplicationBuilder app)
    {
        return app.UseFastEndpoints(options =>
        {
            options.Endpoints.Configurator = endpoint =>
                endpoint.Policies(AuthorizationPolicies.Authenticated);

            options.Versioning.Prefix = "v";
            options.Versioning.PrependToRoute = true;
            options.Endpoints.ShortNames = true;
            options.Serializer.Options.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
            options.Serializer.Options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
            options.Serializer.Options.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;

            options.Binding.UsePropertyNamingPolicy = false;

            options.Errors.ContentType = "application/json";
            options.Errors.ResponseBuilder = (failures, _, _) =>
            {
                var firstError = failures.FirstOrDefault()?.ErrorMessage ?? "Neplatný požadavek.";
                return new ErrorResponse(firstError);
            };

            options.Errors.ProducesMetadataType = typeof(ErrorResponse);
        });
    }
}
