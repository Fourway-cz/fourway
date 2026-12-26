using System.Text.Encodings.Web;
using FastEndpoints;
using Microsoft.AspNetCore.Antiforgery;

namespace Fourway.Core.Features.Auth;

/// <summary>Zobrazí potvrzovací formulář bez změny stavu účtu metodou GET.</summary>
public sealed class ConfirmEmailPage(
    IAntiforgery antiforgery) : Endpoint<ConfirmEmailPageRequest>
{
    public override void Configure()
    {
        Get("/auth/confirm-email");
        Version(1);
        AllowAnonymous();

        Summary(summary =>
        {
            summary.Summary = "Potvrzení e-mailu";
            summary.Description = "Zobrazí formulář, který po výslovném odeslání potvrdí e-mail.";
            summary.Response(200, "Potvrzovací formulář.");
        });
    }

    public override async Task HandleAsync(
        ConfirmEmailPageRequest request,
        CancellationToken cancellationToken)
    {
        HttpContext.Response.ContentType = "text/html; charset=utf-8";
        HttpContext.Response.Headers.CacheControl = "no-store";
        HttpContext.Response.Headers.ContentSecurityPolicy =
            "default-src 'none'; form-action 'self'; base-uri 'none'; frame-ancestors 'none'";
        HttpContext.Response.Headers["Referrer-Policy"] = "no-referrer";
        HttpContext.Response.Headers.XContentTypeOptions = "nosniff";

        var form = string.IsNullOrWhiteSpace(request.UserId) || string.IsNullOrWhiteSpace(request.Code)
            ? "<p>Odkaz není platný. Požádejte o nový potvrzovací e-mail.</p>"
            : CreateConfirmationForm(request);

        await HttpContext.Response.WriteAsync(
            $"""
            <!doctype html>
            <html lang="cs">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <title>Potvrzení e-mailu - Fourway</title>
            </head>
            <body>
              <main>
                <h1>Potvrzení e-mailové adresy</h1>
                {form}
              </main>
            </body>
            </html>
            """,
            cancellationToken);
    }

    private string CreateConfirmationForm(ConfirmEmailPageRequest request)
    {
        var tokenSet = antiforgery.GetAndStoreTokens(HttpContext);
        var userId = HtmlEncoder.Default.Encode(request.UserId!);
        var code = HtmlEncoder.Default.Encode(request.Code!);
        var requestToken = HtmlEncoder.Default.Encode(tokenSet.RequestToken!);

        return $"""
            <p>Potvrzení dokončíte stisknutím tlačítka.</p>
            <form method="post" action="/api/v1/auth/confirm-email">
              <input type="hidden" name="UserId" value="{userId}">
              <input type="hidden" name="Code" value="{code}">
              <input type="hidden" name="{HtmlEncoder.Default.Encode(tokenSet.FormFieldName)}" value="{requestToken}">
              <button type="submit">Potvrdit e-mail</button>
            </form>
            """;
    }
}
