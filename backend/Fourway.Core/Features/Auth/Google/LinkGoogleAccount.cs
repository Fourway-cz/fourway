using FastEndpoints;
using Fourway.Core.Infrastructure.Authentication;
using Fourway.Core.Infrastructure.Authentication.Google;
using Fourway.Core.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Fourway.Core.Features.Auth.Google;

/// <summary>Zahájí explicitní propojení Google účtu s přihlášeným lokálním účtem.</summary>
public sealed class LinkGoogleAccount(
    IOptions<GoogleAuthOptions> googleOptions,
    IOptions<AuthOptions> authOptions,
    UserManager<User> userManager)
    : Endpoint<LinkGoogleAccountRequest, LinkGoogleAccountResponse>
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
                "Ověří přihlášeného uživatele a vrátí JSON s absolutní URL pro " +
                "přesměrování prohlížeče na Google. Prohlížeč na vrácenou URL musí " +
                "přejít plnohodnotnou navigací, ne přes fetch. Po návratu z Google " +
                "backend Google účet propojí s aktuálním lokálním účtem a přesměruje " +
                "prohlížeč na return_url, případně na frontendovou stránku " +
                "/prihlaseni?error=<kód> (link_not_available, link_conflict, " +
                "email_mismatch, email_unverified, provider_already_linked, " +
                "invalid_callback).";
            summary.Response<LinkGoogleAccountResponse>(
                200,
                "JSON s URL pro přesměrování prohlížeče na Google v poli redirect_url.");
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

        var properties = new AuthenticationProperties
        {
            RedirectUri = authOptions.Value.BuildPublicApiUrl(GoogleAuthDefaults.CompletionPath)
        };
        properties.Items[AuthPropertyNames.ReturnUrl] = returnUrl;
        properties.Items[AuthPropertyNames.Mode] = AuthModes.Link;
        properties.Items[AuthPropertyNames.UserId] = user.Id.ToString();

        await HttpContext.ChallengeAsync(GoogleAuthDefaults.Scheme, properties);

        var redirectUrl = HttpContext.Response.Headers.Location.ToString();
        if (string.IsNullOrWhiteSpace(redirectUrl))
        {
            HttpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await HttpContext.Response.WriteAsJsonAsync(
                new ErrorResponse("Nepodařilo se vytvořit přesměrování na Google."),
                cancellationToken);
            return;
        }

        HttpContext.Response.Headers.Remove("Location");
        HttpContext.Response.StatusCode = StatusCodes.Status200OK;
        await HttpContext.Response.WriteAsJsonAsync(
            new LinkGoogleAccountResponse(redirectUrl),
            cancellationToken);
    }
}
