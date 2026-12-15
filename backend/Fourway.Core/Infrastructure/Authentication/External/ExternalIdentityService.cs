using Fourway.Core.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Fourway.Core.Infrastructure.Authentication.External;

/// <summary>
/// Pravidla pro napojení externích identit na lokální účty. Nezná HTTP,
/// cookies ani OAuth; díky tomu je znovupoužitelná pro web i budoucí mobil.
/// </summary>
public sealed class ExternalIdentityService(
    UserManager<User> userManager,
    DbContext dbContext)
{
    public async Task<ExternalSignInResult> ResolveSignInAsync(
        VerifiedExternalIdentity identity,
        CancellationToken cancellationToken)
    {
        if (!identity.IsValid)
        {
            return new ExternalSignInResult(ExternalSignInStatus.InvalidIdentity, null, false);
        }

        if (!identity.EmailVerified)
        {
            return new ExternalSignInResult(ExternalSignInStatus.EmailUnverified, null, false);
        }

        var linkedUser = await userManager.FindByLoginAsync(
            identity.Provider,
            identity.Subject);

        if (linkedUser is not null)
        {
            return await EvaluateExistingUserAsync(linkedUser);
        }

        var emailOwner = await userManager.FindByEmailAsync(identity.Email.Trim());
        if (emailOwner is not null)
        {
            return new ExternalSignInResult(ExternalSignInStatus.AccountExists, null, false);
        }

        return await CreateUserAsync(identity, cancellationToken);
    }

    public async Task<ExternalLinkStatus> LinkAsync(
        Guid currentUserId,
        VerifiedExternalIdentity identity,
        CancellationToken cancellationToken)
    {
        if (!identity.IsValid)
        {
            return ExternalLinkStatus.InvalidIdentity;
        }

        if (!identity.EmailVerified)
        {
            return ExternalLinkStatus.EmailUnverified;
        }

        var user = await userManager.FindByIdAsync(currentUserId.ToString());
        if (user is null || !user.EmailConfirmed)
        {
            return ExternalLinkStatus.InvalidIdentity;
        }

        var linkedUser = await userManager.FindByLoginAsync(
            identity.Provider,
            identity.Subject);

        if (linkedUser is not null)
        {
            return linkedUser.Id == currentUserId
                ? ExternalLinkStatus.AlreadyLinked
                : ExternalLinkStatus.LinkConflict;
        }

        var emailOwner = await userManager.FindByEmailAsync(identity.Email.Trim());
        if (emailOwner is null || emailOwner.Id != currentUserId)
        {
            return ExternalLinkStatus.EmailMismatch;
        }

        var existingLogins = await userManager.GetLoginsAsync(user);
        if (existingLogins.Any(login =>
                string.Equals(
                    login.LoginProvider,
                    identity.Provider,
                    StringComparison.Ordinal)))
        {
            return ExternalLinkStatus.ProviderAlreadyLinked;
        }

        try
        {
            var result = await userManager.AddLoginAsync(
                user,
                new UserLoginInfo(
                    identity.Provider,
                    identity.Subject,
                    identity.DisplayName ?? identity.Provider));

            if (result.Succeeded)
            {
                return ExternalLinkStatus.Success;
            }

            return ExternalLinkStatus.InvalidIdentity;
        }
        catch (DbUpdateException)
        {
            var racedLogin = await userManager.FindByLoginAsync(
                identity.Provider,
                identity.Subject);

            return racedLogin?.Id == currentUserId
                ? ExternalLinkStatus.AlreadyLinked
                : ExternalLinkStatus.LinkConflict;
        }
    }

    private async Task<ExternalSignInResult> CreateUserAsync(
        VerifiedExternalIdentity identity,
        CancellationToken cancellationToken)
    {
        var strategy = dbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction =
                await dbContext.Database.BeginTransactionAsync(cancellationToken);

            var email = identity.Email.Trim();
            var user = new User
            {
                Id = Guid.NewGuid(),
                Email = email,
                UserName = email,
                EmailConfirmed = true
            };

            IdentityResult createResult;
            try
            {
                createResult = await userManager.CreateAsync(user);
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync(cancellationToken);
                dbContext.ChangeTracker.Clear();
                return await ResolveCreationConflictAsync(identity);
            }

            if (!createResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                dbContext.ChangeTracker.Clear();

                if (createResult.Errors.Any(error =>
                        error.Code is "DuplicateEmail" or "DuplicateUserName"))
                {
                    return await ResolveCreationConflictAsync(identity);
                }

                return new ExternalSignInResult(
                    ExternalSignInStatus.InvalidIdentity,
                    null,
                    false);
            }

            IdentityResult loginResult;
            try
            {
                loginResult = await userManager.AddLoginAsync(
                    user,
                    new UserLoginInfo(
                        identity.Provider,
                        identity.Subject,
                        identity.DisplayName ?? identity.Provider));
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync(cancellationToken);
                dbContext.ChangeTracker.Clear();
                return await ResolveCreationConflictAsync(identity);
            }

            if (!loginResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                dbContext.ChangeTracker.Clear();
                return await ResolveCreationConflictAsync(identity);
            }

            await transaction.CommitAsync(cancellationToken);
            return ExternalSignInResult.Success(user, created: true);
        });
    }

    private async Task<ExternalSignInResult> ResolveCreationConflictAsync(
        VerifiedExternalIdentity identity)
    {
        var linkedUser = await userManager.FindByLoginAsync(
            identity.Provider,
            identity.Subject);

        if (linkedUser is not null)
        {
            return await EvaluateExistingUserAsync(linkedUser);
        }

        var emailOwner = await userManager.FindByEmailAsync(identity.Email.Trim());
        if (emailOwner is not null)
        {
            return new ExternalSignInResult(ExternalSignInStatus.AccountExists, null, false);
        }

        return new ExternalSignInResult(ExternalSignInStatus.InvalidIdentity, null, false);
    }

    private async Task<ExternalSignInResult> EvaluateExistingUserAsync(User user)
    {
        if (!user.EmailConfirmed)
        {
            return new ExternalSignInResult(ExternalSignInStatus.AccountExists, null, false);
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            return new ExternalSignInResult(ExternalSignInStatus.LockedOut, null, false);
        }

        return ExternalSignInResult.Success(user, created: false);
    }
}
