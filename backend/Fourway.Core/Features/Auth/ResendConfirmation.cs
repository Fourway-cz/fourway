using FastEndpoints;
using FluentValidation;
using Fourway.Core.Infrastructure.Authentication;
using Fourway.Core.Infrastructure.Email;
using Fourway.Core.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using System.Text;
using System.Text.Encodings.Web;

namespace Fourway.Core.Features.Auth;

public sealed class ResendConfirmationValidator : Validator<ResendConfirmationRequest>
{
    public ResendConfirmationValidator()
    {
        RuleFor(request => request.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(256);
    }
}

/// <summary>Odešle znovu potvrzovací e-mail bez prozrazení existence účtu.</summary>
public sealed class ResendConfirmation(
    UserManager<User> userManager,
    IEmailSender emailSender,
    IOptions<AuthOptions> authOptions)
    : Endpoint<ResendConfirmationRequest, RegistrationResponse>
{
    private const string GenericResponse =
        "Pokud účet potřebuje potvrzení, pošleme na jeho adresu e-mail.";

    public override void Configure()
    {
        Post("/auth/resend-confirmation");
        Version(1);
        AllowAnonymous();
        Options(options => options.RequireRateLimiting(RateLimitPolicies.Authentication));

        Summary(summary =>
        {
            summary.Summary = "Opětovné zaslání potvrzovacího e-mailu";
            summary.Description = "Odešle potvrzovací odkaz, pokud účet existuje a čeká na potvrzení.";
            summary.Response<RegistrationResponse>(202, "Pokud je to potřeba, pokyny budou odeslány.");
        });
    }

    public override async Task HandleAsync(
        ResendConfirmationRequest request,
        CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is not null && !user.EmailConfirmed)
        {
            var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
            var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
            var origin = authOptions.Value.PublicOrigin.TrimEnd('/');
            var confirmationUrl =
                $"{origin}/api/v1/auth/confirm-email?UserId={Uri.EscapeDataString(user.Id.ToString())}" +
                $"&code={Uri.EscapeDataString(encodedToken)}";
            var safeConfirmationUrl = HtmlEncoder.Default.Encode(confirmationUrl);

            await emailSender.SendAsync(
                user.Email!,
                "Potvrďte svou e-mailovou adresu",
                $"<p>Pokračujte kliknutím na tento odkaz:</p><p><a href=\"{safeConfirmationUrl}\">Potvrdit e-mail</a></p>",
                $"Pro potvrzení e-mailové adresy otevřete tento odkaz: {confirmationUrl}",
                cancellationToken);
        }

        await Send.ResponseAsync(
            new RegistrationResponse(GenericResponse),
            StatusCodes.Status202Accepted,
            cancellation: cancellationToken);
    }
}
