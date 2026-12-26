using Fourway.Core.Models;

namespace Fourway.Core.Infrastructure.Authentication.External;

public enum ExternalSignInStatus
{
    Success,
    AccountExists,
    EmailUnverified,
    LockedOut,
    InvalidIdentity
}

public sealed record ExternalSignInResult(
    ExternalSignInStatus Status,
    User? User,
    bool Created)
{
    public static ExternalSignInResult Success(User user, bool created) =>
        new(ExternalSignInStatus.Success, user, created);
}

public enum ExternalLinkStatus
{
    Success,
    AlreadyLinked,
    LinkConflict,
    EmailMismatch,
    EmailUnverified,
    ProviderAlreadyLinked,
    InvalidIdentity
}
