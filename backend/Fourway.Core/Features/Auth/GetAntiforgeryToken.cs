using FastEndpoints;
using Fourway.Core.Models;
using Microsoft.AspNetCore.Antiforgery;

namespace Fourway.Core.Features.Auth;

/// <summary>Vytvoří antiforgery cookie a požadavkový token pro webový klient.</summary>
public sealed class GetAntiforgeryToken(IAntiforgery antiforgery)
    : EndpointWithoutRequest<AntiforgeryTokenResponse>
{
    public override void Configure()
    {
        Get("/auth/antiforgery");
        Version(1);
        AllowAnonymous();

        Summary(summary =>
        {
            summary.Summary = "Antiforgery token";
            summary.Description = "Vydá token požadovaný pro změnové API požadavky.";
            summary.Response<AntiforgeryTokenResponse>(200, "Token a odpovídající cookie.");
        });
    }

    public override async Task HandleAsync(CancellationToken cancellationToken)
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        await Send.OkAsync(
            new AntiforgeryTokenResponse(tokens.RequestToken!),
            cancellation: cancellationToken);
    }
}
