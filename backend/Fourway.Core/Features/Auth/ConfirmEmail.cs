using FastEndpoints;
using FluentValidation;
using Fourway.Core.Infrastructure.Authentication;
using Fourway.Core.Features.Common;
using Fourway.Core.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using System.Text;

namespace Fourway.Core.Features.Auth;

public sealed class ConfirmEmailValidator : Validator<ConfirmEmailRequest>
{
    public ConfirmEmailValidator()
    {
        RuleFor(request => request.UserId)
            .NotEmpty()
            .MaximumLength(64);

        RuleFor(request => request.Code)
            .NotEmpty()
            .MaximumLength(4096);
    }
}

/// <summary>Potvrdí e-mail pomocí jednorázového Identity tokenu a antiforgery ochrany.</summary>
public sealed class ConfirmEmail(UserManager<User> userManager)
    : Endpoint<ConfirmEmailRequest, AuthMessageResponse>
{
    public override void Configure()
    {
        Post("/auth/confirm-email");
        Version(1);
        AllowAnonymous();
        AllowFormData(urlEncoded: true);
        Options(options => options.RequireRateLimiting(RateLimitPolicies.Authentication));

        Summary(summary =>
        {
            summary.Summary = "Dokončení potvrzení e-mailu";
            summary.Description = "Potvrdí e-mail až po výslovném odeslání formuláře.";
            summary.Response<AuthMessageResponse>(200, "E-mail byl potvrzen.");
            summary.Response<ErrorResponse>(400, "Potvrzovací odkaz není platný.");
        });
    }

    public override async Task HandleAsync(
        ConfirmEmailRequest request,
        CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(request.UserId);
        if (user is null)
        {
            await WriteInvalidLinkAsync(cancellationToken);
            return;
        }

        byte[] tokenBytes;
        try
        {
            tokenBytes = WebEncoders.Base64UrlDecode(request.Code);
        }
        catch (FormatException)
        {
            await WriteInvalidLinkAsync(cancellationToken);
            return;
        }

        var result = await userManager.ConfirmEmailAsync(
            user,
            Encoding.UTF8.GetString(tokenBytes));

        if (!result.Succeeded)
        {
            await WriteInvalidLinkAsync(cancellationToken);
            return;
        }

        await Send.OkAsync(
            new AuthMessageResponse("E-mailová adresa byla potvrzena. Nyní se můžete přihlásit."),
            cancellation: cancellationToken);
    }

    private async Task WriteInvalidLinkAsync(CancellationToken cancellationToken)
    {
        HttpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
        await HttpContext.Response.WriteAsJsonAsync(
            new ErrorResponse("Potvrzovací odkaz není platný nebo vypršel."),
            cancellationToken);
    }
}
