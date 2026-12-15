using FastEndpoints;
using Fourway.Core.Infrastructure.Authentication;
using Fourway.Core.Infrastructure.Authentication.Google;
using Fourway.Core.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Fourway.Core.Features.Auth.Google;

/// <summary>Zahájí explicitní propojení Google účtu s přihlášeným lokálním účtem.</summary>
public sealed class LinkGoogleAccount(
    IOptions<GoogleAuthOptions> googleOptions,
    IOptions<AuthOptions> authOptions,
    UserManager<User> userManager)
    : Endpoint<LinkGoogleAccountRequest>
{
    public override void Configure()
    {
        Post("/auth/google/link");
        Version(1);
        Options(options => options.RequireRateLimiting(RateLimitPolicies.Authentication));

        Summary(summary =>
        {
            summary.Summary = "Propojení Google účtu";
            summary.Description =
                "Přesměruje přihlášeného uživatele na Google a po návratu propojí " +
                "Google účet s aktuálním lokálním účtem.";
            summary.Response(302, "Přesměrování na Google.");
            summary.Response<ErrorResponse>(400, "Neplatná návratová adresa.");
            summary.Response(401, "Uživatel není přihlášen.");
            summary.Response<ErrorResponse>(503, "Google přihlášení není nakonfigurované.");
        });
    }

    public override async Task HandleAsync(
        LinkGoogleAccountRequest request,
        CancellationToken cancellationToken)
    {
        if (!googleOptions.Value.IsConfigured)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await HttpContext.Response.WriteAsJsonAsync(
                new ErrorResponse("Přihlášení přes Google není dostupné."),
                cancellationToken);
            return;
        }

        var user = await userManager.GetUserAsync(HttpContext.User);
        if (user is null)
        {
            await Send.UnauthorizedAsync(cancellationToken);
            return;
        }

        if (!ReturnUrlValidation.TryNormalize(request.ReturnUrl, out var returnUrl))
        {
            HttpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            await HttpContext.Response.WriteAsJsonAsync(
                new ErrorResponse("Návratová adresa není platná."),
                cancellationToken);
            return;
        }

        var properties = new Microsoft.AspNetCore.Authentication.AuthenticationProperties
        {
            RedirectUri = authOptions.Value.BuildPublicApiUrl(GoogleAuthDefaults.CompletionPath)
        };
        properties.Items[AuthPropertyNames.ReturnUrl] = returnUrl;
        properties.Items[AuthPropertyNames.Mode] = AuthModes.Link;
        properties.Items[AuthPropertyNames.UserId] = user.Id.ToString();

        await Send.ResultAsync(
            Results.Challenge(properties, [GoogleAuthDefaults.Scheme]));
    }
}
