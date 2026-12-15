using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.Extensions.Options;

namespace Fourway.Core.Infrastructure.Authentication.Google;

/// <summary>
/// Google handler, který Googlu posílá veřejnou callback adresu webového originu.
/// Backend za Next.js proxy vidí interní cestu bez prefixu /api.
/// </summary>
public sealed class FourwayGoogleHandler(
    IOptionsMonitor<GoogleOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IOptions<AuthOptions> authOptions)
    : GoogleHandler(options, logger, encoder)
{
    private string PublicCallbackUrl =>
        authOptions.Value.BuildPublicApiUrl(GoogleAuthDefaults.InternalCallbackPath);

    protected override string BuildChallengeUrl(
        AuthenticationProperties properties,
        string redirectUri)
        => base.BuildChallengeUrl(properties, PublicCallbackUrl);

    protected override Task<OAuthTokenResponse> ExchangeCodeAsync(
        OAuthCodeExchangeContext context)
        => base.ExchangeCodeAsync(
            new OAuthCodeExchangeContext(
                context.Properties,
                context.Code,
                PublicCallbackUrl));
}
