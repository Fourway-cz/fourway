using System.Security.Claims;
using FastEndpoints;
using Fourway.Core.Infrastructure.Authentication.External;
using Fourway.Core.Infrastructure.Authentication;
using Fourway.Core.Infrastructure.Authentication.Google;
using Fourway.Core.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Fourway.Core.Features.Auth.Google;

/// <summary>
/// Dokončí Google přihlášení nebo propojení účtu po návratu z Google.
/// Externí ticket je jednorázový a maže se před vydáním aplikační session.
/// </summary>
public sealed class CompleteGoogleSignIn(
    ExternalIdentityService externalIdentityService,
    SignInManager<User> signInManager,
    UserManager<User> userManager,
    IOptions<AuthOptions> authOptions)
    : EndpointWithoutRequest
{
    public override void Configure()
    {
        Get("/auth/google/complete");
        Version(1);
        AllowAnonymous();
        Options(options => options.RequireRateLimiting(RateLimitPolicies.Authentication));

        Summary(summary =>
        {
            summary.Summary = "Dokončení Google přihlášení";
            summary.Description =
                "Zpracuje externí Google ticket a vydá webovou autentizační cookie " +
                "nebo propojí Google účet s aktuálním uživatelem. Při neúspěchu " +
                "přesměruje prohlížeč na frontendovou cestu /prihlaseni?error=<kód> " +
                "(google_cancelled, invalid_callback, google_error, provider_unavailable, " +
                "account_exists, email_unverified, locked_out, link_not_available, " +
                "link_conflict, email_mismatch, provider_already_linked).";
            summary.Response(
                302,
                "Přesměrování zpět do webové aplikace, případně na /prihlaseni?error=<kód>.");
        });
    }

    public override async Task HandleAsync(CancellationToken cancellationToken)
    {
        var externalTicket = await HttpContext.AuthenticateAsync(
            IdentityConstants.ExternalScheme);

        if (!externalTicket.Succeeded
            || externalTicket.Principal is null
            || externalTicket.Properties is null)
        {
            await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
            await RedirectToLoginAsync("invalid_callback");
            return;
        }

        var principal = externalTicket.Principal;
        var properties = externalTicket.Properties;

        var returnUrl = ReturnUrlValidation.TryNormalize(
            GetItem(properties, AuthPropertyNames.ReturnUrl),
            out var safeReturnUrl)
            ? safeReturnUrl
            : "/";
        var mode = GetItem(properties, AuthPropertyNames.Mode);
        var rememberMe = bool.TryParse(
            GetItem(properties, AuthPropertyNames.RememberMe),
            out var parsedRememberMe) && parsedRememberMe;

        var subject = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var email = principal.FindFirstValue(ClaimTypes.Email);
        var emailVerified = string.Equals(
            principal.FindFirstValue(GoogleAuthDefaults.EmailVerifiedClaim),
            "true",
            StringComparison.OrdinalIgnoreCase);
        var displayName = principal.FindFirstValue(ClaimTypes.Name);

        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);

        if (string.IsNullOrWhiteSpace(subject)
            || string.IsNullOrWhiteSpace(email)
            || !IsGoogleIdentity(principal))
        {
            await RedirectToLoginAsync("invalid_callback");
            return;
        }

        var identity = new VerifiedExternalIdentity(
            GoogleAuthDefaults.Provider,
            subject,
            email,
            emailVerified,
            displayName);

        if (string.Equals(mode, AuthModes.Link, StringComparison.Ordinal))
        {
            await CompleteLinkAsync(properties, identity, returnUrl, cancellationToken);
            return;
        }

        var result = await externalIdentityService.ResolveSignInAsync(
            identity,
            cancellationToken);

        if (result.Status != ExternalSignInStatus.Success || result.User is null)
        {
            await RedirectToLoginAsync(GetSignInErrorCode(result.Status));
            return;
        }

        RememberMeSession.SetRequested(HttpContext, rememberMe);

        await signInManager.SignInAsync(
            result.User,
            isPersistent: rememberMe,
            authenticationMethod: GoogleAuthDefaults.Provider);

        await Send.ResultAsync(
            Results.Redirect(authOptions.Value.BuildWebUrl(returnUrl)));
    }

    private async Task CompleteLinkAsync(
        AuthenticationProperties properties,
        VerifiedExternalIdentity identity,
        string returnUrl,
        CancellationToken cancellationToken)
    {
        var currentUser = await userManager.GetUserAsync(HttpContext.User);
        var storedUserId = GetItem(properties, AuthPropertyNames.UserId);

        if (currentUser is null
            || !Guid.TryParse(storedUserId, out var userId)
            || currentUser.Id != userId)
        {
            await RedirectToLoginAsync("link_not_available");
            return;
        }

        var status = await externalIdentityService.LinkAsync(
            currentUser.Id,
            identity,
            cancellationToken);

        if (status is not (ExternalLinkStatus.Success or ExternalLinkStatus.AlreadyLinked))
        {
            await RedirectToLoginAsync(GetLinkErrorCode(status));
            return;
        }

        await Send.ResultAsync(
            Results.Redirect(authOptions.Value.BuildWebUrl(returnUrl)));
    }

    private static string? GetItem(
        AuthenticationProperties properties,
        string key) =>
        properties.Items.TryGetValue(key, out var value) ? value : null;

    private static bool IsGoogleIdentity(ClaimsPrincipal principal) =>
        principal.Identities.Any(identity =>
            string.Equals(
                identity.AuthenticationType,
                GoogleAuthDefaults.Scheme,
                StringComparison.Ordinal));

    private static string GetSignInErrorCode(ExternalSignInStatus status) =>
        status switch
        {
            ExternalSignInStatus.AccountExists => "account_exists",
            ExternalSignInStatus.EmailUnverified => "email_unverified",
            ExternalSignInStatus.LockedOut => "locked_out",
            _ => "invalid_callback"
        };

    private static string GetLinkErrorCode(ExternalLinkStatus status) =>
        status switch
        {
            ExternalLinkStatus.LinkConflict => "link_conflict",
            ExternalLinkStatus.EmailMismatch => "email_mismatch",
            ExternalLinkStatus.EmailUnverified => "email_unverified",
            ExternalLinkStatus.ProviderAlreadyLinked => "provider_already_linked",
            _ => "invalid_callback"
        };

    private Task RedirectToLoginAsync(string errorCode) =>
        Send.ResultAsync(
            Results.Redirect(AuthWebPaths.BuildErrorUrl(authOptions.Value, errorCode)));
}
