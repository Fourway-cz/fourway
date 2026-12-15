using Fourway.Core.Infrastructure.Authentication.External;
using Fourway.Core.Models;
using Fourway.Core.Tests.Identity;
using Microsoft.AspNetCore.Identity;
using Xunit;

namespace Fourway.Core.Tests.Authentication;

public sealed class ExternalIdentityServiceTests
{
    private const string Provider = "Google";

    private static VerifiedExternalIdentity Google(
        string subject = "google-sub-1",
        string email = "jan@example.com",
        bool emailVerified = true,
        string? displayName = "Jan Novák") =>
        new(Provider, subject, email, emailVerified, displayName);

    [Fact]
    public async Task FirstSignIn_CreatesConfirmedUserWithoutPassword()
    {
        await using var host = new IdentityTestHost();

        var result = await host.Service.ResolveSignInAsync(
            Google(email: "  Jan@Example.com "),
            CancellationToken.None);

        Assert.Equal(ExternalSignInStatus.Success, result.Status);
        Assert.True(result.Created);
        Assert.NotNull(result.User);
        Assert.Equal("Jan@Example.com", result.User.Email);
        Assert.True(result.User.EmailConfirmed);
        Assert.False(await host.UserManager.HasPasswordAsync(result.User));

        var logins = await host.UserManager.GetLoginsAsync(result.User);
        var login = Assert.Single(logins);
        Assert.Equal(Provider, login.LoginProvider);
        Assert.Equal("google-sub-1", login.ProviderKey);
    }

    [Fact]
    public async Task RepeatedSignIn_ReturnsSameUser()
    {
        await using var host = new IdentityTestHost();

        var first = await host.Service.ResolveSignInAsync(Google(), CancellationToken.None);
        var second = await host.Service.ResolveSignInAsync(Google(), CancellationToken.None);

        Assert.Equal(ExternalSignInStatus.Success, second.Status);
        Assert.False(second.Created);
        Assert.Equal(first.User!.Id, second.User!.Id);
        Assert.Single(host.DbContext.Users);
    }

    [Fact]
    public async Task ExistingEmailWithoutLogin_IsNotLinkedAutomatically()
    {
        await using var host = new IdentityTestHost();
        var localUser = await CreateLocalUserAsync(host, "jan@example.com");

        var result = await host.Service.ResolveSignInAsync(Google(), CancellationToken.None);

        Assert.Equal(ExternalSignInStatus.AccountExists, result.Status);
        Assert.Null(result.User);
        Assert.Empty(await host.UserManager.GetLoginsAsync(localUser));
        Assert.Single(host.DbContext.Users);
    }

    [Fact]
    public async Task DifferentGoogleAccountWithSameEmail_DoesNotMerge()
    {
        await using var host = new IdentityTestHost();
        var first = await host.Service.ResolveSignInAsync(Google(), CancellationToken.None);

        var second = await host.Service.ResolveSignInAsync(
            Google(subject: "google-sub-2"),
            CancellationToken.None);

        Assert.Equal(ExternalSignInStatus.AccountExists, second.Status);
        Assert.Single(host.DbContext.Users);
        Assert.Single(await host.UserManager.GetLoginsAsync(first.User!));
    }

    [Fact]
    public async Task UnverifiedEmail_IsRejectedBeforeCreatingUser()
    {
        await using var host = new IdentityTestHost();

        var result = await host.Service.ResolveSignInAsync(
            Google(emailVerified: false),
            CancellationToken.None);

        Assert.Equal(ExternalSignInStatus.EmailUnverified, result.Status);
        Assert.Empty(host.DbContext.Users);
    }

    [Fact]
    public async Task MissingIdentityData_IsInvalid()
    {
        await using var host = new IdentityTestHost();

        var result = await host.Service.ResolveSignInAsync(
            new VerifiedExternalIdentity(Provider, string.Empty, "jan@example.com", true, null),
            CancellationToken.None);

        Assert.Equal(ExternalSignInStatus.InvalidIdentity, result.Status);
    }

    [Fact]
    public async Task LockedOutUser_IsRejected()
    {
        await using var host = new IdentityTestHost();
        var user = await CreateLocalUserAsync(host, "jan@example.com");
        await host.UserManager.AddLoginAsync(user, new UserLoginInfo(Provider, "google-sub-1", Provider));
        await host.UserManager.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(15));

        var result = await host.Service.ResolveSignInAsync(Google(), CancellationToken.None);

        Assert.Equal(ExternalSignInStatus.LockedOut, result.Status);
        Assert.Null(result.User);
    }

    [Fact]
    public async Task UnconfirmedUserWithLogin_IsRejected()
    {
        await using var host = new IdentityTestHost();
        var user = await CreateLocalUserAsync(host, "jan@example.com", confirmed: false);
        await host.UserManager.AddLoginAsync(user, new UserLoginInfo(Provider, "google-sub-1", Provider));

        var result = await host.Service.ResolveSignInAsync(Google(), CancellationToken.None);

        Assert.Equal(ExternalSignInStatus.AccountExists, result.Status);
        Assert.Null(result.User);
    }

    [Fact]
    public async Task Link_MatchingEmail_AddsLogin()
    {
        await using var host = new IdentityTestHost();
        var user = await CreateLocalUserAsync(host, "jan@example.com");

        var status = await host.Service.LinkAsync(user.Id, Google(), CancellationToken.None);

        Assert.Equal(ExternalLinkStatus.Success, status);
        var linked = await host.UserManager.FindByLoginAsync(Provider, "google-sub-1");
        Assert.Equal(user.Id, linked!.Id);
    }

    [Fact]
    public async Task Link_IsIdempotentForSameUser()
    {
        await using var host = new IdentityTestHost();
        var user = await CreateLocalUserAsync(host, "jan@example.com");

        await host.Service.LinkAsync(user.Id, Google(), CancellationToken.None);
        var status = await host.Service.LinkAsync(user.Id, Google(), CancellationToken.None);

        Assert.Equal(ExternalLinkStatus.AlreadyLinked, status);
    }

    [Fact]
    public async Task Link_DifferentEmail_IsRejected()
    {
        await using var host = new IdentityTestHost();
        var user = await CreateLocalUserAsync(host, "jan@example.com");

        var status = await host.Service.LinkAsync(
            user.Id,
            Google(email: "jiny@example.com"),
            CancellationToken.None);

        Assert.Equal(ExternalLinkStatus.EmailMismatch, status);
        Assert.Empty(await host.UserManager.GetLoginsAsync(user));
    }

    [Fact]
    public async Task Link_LoginOwnedByAnotherUser_IsConflict()
    {
        await using var host = new IdentityTestHost();
        var first = await CreateLocalUserAsync(host, "jan@example.com");
        var second = await CreateLocalUserAsync(host, "petr@example.com");
        await host.UserManager.AddLoginAsync(
            second,
            new UserLoginInfo(Provider, "google-sub-1", Provider));

        var status = await host.Service.LinkAsync(first.Id, Google(), CancellationToken.None);

        Assert.Equal(ExternalLinkStatus.LinkConflict, status);
        var linked = await host.UserManager.FindByLoginAsync(Provider, "google-sub-1");
        Assert.Equal(second.Id, linked!.Id);
    }

    [Fact]
    public async Task Link_SecondGoogleAccount_IsRejected()
    {
        await using var host = new IdentityTestHost();
        var user = await CreateLocalUserAsync(host, "jan@example.com");
        await host.UserManager.AddLoginAsync(
            user,
            new UserLoginInfo(Provider, "google-sub-1", Provider));

        var status = await host.Service.LinkAsync(
            user.Id,
            Google(subject: "google-sub-2"),
            CancellationToken.None);

        Assert.Equal(ExternalLinkStatus.ProviderAlreadyLinked, status);
        Assert.Null(await host.UserManager.FindByLoginAsync(Provider, "google-sub-2"));
    }

    [Fact]
    public async Task Link_UnverifiedEmail_IsRejected()
    {
        await using var host = new IdentityTestHost();
        var user = await CreateLocalUserAsync(host, "jan@example.com");

        var status = await host.Service.LinkAsync(
            user.Id,
            Google(emailVerified: false),
            CancellationToken.None);

        Assert.Equal(ExternalLinkStatus.EmailUnverified, status);
    }

    private static async Task<User> CreateLocalUserAsync(
        IdentityTestHost host,
        string email,
        bool confirmed = true)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            EmailConfirmed = confirmed
        };

        var result = await host.UserManager.CreateAsync(user, "Heslo12345678!");
        Assert.True(
            result.Succeeded,
            string.Join(", ", result.Errors.Select(error => $"{error.Code}: {error.Description}")));

        return user;
    }
}
