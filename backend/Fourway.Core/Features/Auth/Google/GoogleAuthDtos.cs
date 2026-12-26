using System.ComponentModel.DataAnnotations;
using FastEndpoints;

namespace Fourway.Core.Features.Auth.Google;

public sealed record LinkGoogleAccountRequest
{
    [MaxLength(2048)]
    public string? ReturnUrl { get; init; }
}

public sealed record LinkGoogleAccountResponse(string RedirectUrl);
