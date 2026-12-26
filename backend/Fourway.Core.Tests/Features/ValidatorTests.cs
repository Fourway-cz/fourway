using Fourway.Core.Features.Auth;
using Fourway.Core.Features.Departures;
using Fourway.Core.Features.Journeys;
using Fourway.Core.Features.Stops;
using Xunit;

namespace Fourway.Core.Tests.Features;

public sealed class ValidatorTests
{
    [Fact]
    public void GetJourneysAcceptsValidRequest()
    {
        var result = new GetJourneysValidator().Validate(new GetJourneysRequest(
            Guid.NewGuid(),
            Guid.NewGuid(),
            new DateTime(2026, 1, 5, 8, 0, 0),
            Limit: 100));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void GetJourneysRejectsMissingIdsSameStopsAndBadLimit()
    {
        var validator = new GetJourneysValidator();
        var departure = new DateTime(2026, 1, 5, 8, 0, 0);
        var from = Guid.NewGuid();
        var to = Guid.NewGuid();

        Assert.False(validator.Validate(new GetJourneysRequest(Guid.Empty, to, departure, null)).IsValid);
        Assert.False(validator.Validate(new GetJourneysRequest(from, Guid.Empty, departure, null)).IsValid);
        Assert.False(validator.Validate(new GetJourneysRequest(from, from, departure, null)).IsValid);
        Assert.False(validator.Validate(new GetJourneysRequest(from, to, default, null)).IsValid);
        Assert.False(validator.Validate(new GetJourneysRequest(from, to, departure, 0)).IsValid);
        Assert.False(validator.Validate(new GetJourneysRequest(from, to, departure, 101)).IsValid);
        Assert.True(validator.Validate(new GetJourneysRequest(from, to, departure, 1)).IsValid);
        Assert.True(validator.Validate(new GetJourneysRequest(from, to, departure, null)).IsValid);
    }

    [Fact]
    public void GetDeparturesValidatesStopTimeAndLimit()
    {
        var validator = new GetDeparturesValidator();
        var stopId = Guid.NewGuid();
        var departure = new DateTime(2026, 1, 5, 8, 0, 0);

        Assert.True(validator.Validate(new GetDeparturesRequest(stopId, departure, 50)).IsValid);
        Assert.True(validator.Validate(new GetDeparturesRequest(stopId, departure, null)).IsValid);
        Assert.False(validator.Validate(new GetDeparturesRequest(Guid.Empty, departure, null)).IsValid);
        Assert.False(validator.Validate(new GetDeparturesRequest(stopId, default, null)).IsValid);
        Assert.False(validator.Validate(new GetDeparturesRequest(stopId, departure, 0)).IsValid);
        Assert.False(validator.Validate(new GetDeparturesRequest(stopId, departure, 51)).IsValid);
    }

    [Fact]
    public void GetStopsValidatesLimitAndSearchLength()
    {
        var validator = new GetStopsValidator();

        Assert.True(validator.Validate(new GetStopsRequest(50, new string('a', 200))).IsValid);
        Assert.True(validator.Validate(new GetStopsRequest(null, null)).IsValid);
        Assert.False(validator.Validate(new GetStopsRequest(0, null)).IsValid);
        Assert.False(validator.Validate(new GetStopsRequest(51, null)).IsValid);
        Assert.False(validator.Validate(new GetStopsRequest(null, new string('a', 201))).IsValid);
    }

    [Fact]
    public void RegisterValidatesEmailAndPasswordLength()
    {
        var validator = new RegisterValidator();

        Assert.True(validator.Validate(new RegisterRequest
        {
            Email = "jan@example.com",
            Password = new string('x', 12)
        }).IsValid);
        Assert.False(validator.Validate(new RegisterRequest
        {
            Email = "not-an-email",
            Password = new string('x', 12)
        }).IsValid);
        Assert.False(validator.Validate(new RegisterRequest
        {
            Email = "jan@example.com",
            Password = new string('x', 11)
        }).IsValid);
        Assert.False(validator.Validate(new RegisterRequest
        {
            Email = "jan@example.com",
            Password = new string('x', 129)
        }).IsValid);
    }

    [Fact]
    public void LoginValidatesEmailAndPasswordPresence()
    {
        var validator = new LoginValidator();

        Assert.True(validator.Validate(new LoginRequest
        {
            Email = "jan@example.com",
            Password = "heslo",
            RememberMe = true
        }).IsValid);
        Assert.False(validator.Validate(new LoginRequest
        {
            Email = "not-an-email",
            Password = "heslo"
        }).IsValid);
        Assert.False(validator.Validate(new LoginRequest
        {
            Email = "jan@example.com",
            Password = ""
        }).IsValid);
        Assert.False(validator.Validate(new LoginRequest
        {
            Email = "jan@example.com",
            Password = new string('x', 129)
        }).IsValid);
    }
}
