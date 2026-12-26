using FastEndpoints;
using Fourway.Core.Infrastructure.Authentication;
using Fourway.Core.Infrastructure.Authentication.Google;
using Microsoft.Extensions.Options;

namespace Fourway.Core.Features.Auth.Google;

/// <summary>Zahájí přihlášení přes Google.</summary>
public sealed class StartGoogleSignIn(
    IOptions<GoogleAuthOptions> googleOptions,
    IOptions<AuthOptions> authOptions)
    : EndpointWithoutRequest
{
    public override void Configure()
    {
        Get("/auth/google/start");
        Version(1);
        AllowAnonymous();
        Options(options => options.RequireRateLimiting(RateLimitPolicies.Authentication));

        Summary(summary =>
        {
            summary.Summary = "Přihlášení přes Google";
            summary.Description =
                "Přesměruje prohlížeč na Google. Po návratu vytvoří nebo použije " +
                "lokální účet a vydá webovou autentizační cookie. Pokud Google není " +
                "nakonfigurované, přesměruje na frontendovou stránku " +
                "/prihlaseni?error=provider_unavailable.";
            summary.Response(
                302,
                "Přesměrování na Google, nebo na /prihlaseni?error=provider_unavailable.");
            summary.Response<ErrorResponse>(400, "Neplatná návratová adresa.");
        });
    }

    public override async Task HandleAsync(CancellationToken cancellationToken)
    {
        if (!googleOptions.Value.IsConfigured)
        {
            await Send.ResultAsync(
                Results.Redirect(
                    AuthWebPaths.BuildErrorUrl(authOptions.Value, "provider_unavailable")));
            return;
        }

        var query = HttpContext.Request.Query;
        if (!ReturnUrlValidation.TryNormalize(
                query["return_url"].ToString(),
                out var returnUrl))
        {
            HttpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            await HttpContext.Response.WriteAsJsonAsync(
                new ErrorResponse("Návratová adresa není platná."),
                cancellationToken);
            return;
        }

        var rememberMe = bool.TryParse(
            query["remember_me"].ToString(),
            out var parsedRememberMe) && parsedRememberMe;

        var properties = new Microsoft.AspNetCore.Authentication.AuthenticationProperties
        {
            RedirectUri = authOptions.Value.BuildPublicApiUrl(GoogleAuthDefaults.CompletionPath)
        };
        properties.Items[AuthPropertyNames.ReturnUrl] = returnUrl;
        properties.Items[AuthPropertyNames.RememberMe] = rememberMe ? "true" : "false";
        properties.Items[AuthPropertyNames.Mode] = AuthModes.SignIn;

        await Send.ResultAsync(
            Results.Challenge(properties, [GoogleAuthDefaults.Scheme]));
    }
}
