using Galileo.BusinessLogic.Auth;
using Xunit;

namespace Galileo_API.Tests;

public class AuthenticatorEmailChallengesTests
{
    [Theory]
    [InlineData("APP", false, "MAIL")]
    [InlineData("APP", true, "APP")]
    [InlineData("MAIL", false, "MAIL")]
    public void DisabledAppUsesMailWithoutChangingOtherMethods(string method, bool enabled, string expected)
    {
        Assert.Equal(expected, MfaPolicy.MetodoConContingencia(method, enabled));
    }

    [Fact]
    public void CodeIsBoundToSessionAndConsumedOnce()
    {
        var store = new AuthenticatorEmailChallenges();
        var now = DateTime.UtcNow;
        var code = store.Start(4, "session-1", now)!;
        Assert.False(store.Verify(4, "session-2", code, now));
        Assert.True(store.Verify(4, "session-1", code, now));
        Assert.True(store.CanConfirm(4, "session-1", now));
        Assert.False(store.CanConfirm(4, "session-2", now));
        Assert.False(store.CanConfirm(4, "session-1", now.AddMinutes(6)));
        Assert.False(store.Verify(4, "session-1", code, now));
    }

    [Fact]
    public void OtherSessionCannotReplaceAnUnexpiredCode()
    {
        var store = new AuthenticatorEmailChallenges();
        var now = DateTime.UtcNow;
        var code = store.Start(4, "session-1", now)!;
        Assert.Null(store.Start(4, "session-2", now.AddMinutes(3)));
        Assert.True(store.Verify(4, "session-1", code, now.AddMinutes(3)));
        Assert.NotNull(store.Start(4, "session-2", now.AddMinutes(9)));
    }

    [Fact]
    public void OtherSessionCannotReplaceAnActiveEnrollmentGrant()
    {
        var store = new AuthenticatorEmailChallenges();
        var now = DateTime.UtcNow;
        var code = store.Start(4, "session-1", now)!;
        Assert.True(store.Verify(4, "session-1", code, now));
        Assert.Null(store.Start(4, "session-2", now.AddMinutes(3)));
        Assert.True(store.CanConfirm(4, "session-1", now.AddMinutes(3)));
        Assert.NotNull(store.Start(4, "session-2", now.AddMinutes(6)));
    }

    [Fact]
    public void ExpiredAndRepeatedAttemptsAreRejected()
    {
        var store = new AuthenticatorEmailChallenges();
        var now = DateTime.UtcNow;
        var code = store.Start(4, "session-1", now)!;
        Assert.Null(store.Start(4, "session-1", now));
        var invalid = code == "000000" ? "000001" : "000000";
        for (var i = 0; i < 5; i++) Assert.False(store.Verify(4, "session-1", invalid, now));
        Assert.False(store.Verify(4, "session-1", code, now));
        Assert.Null(store.Start(4, "session-1", now.AddMinutes(3)));
        Assert.False(store.Verify(4, "session-1", code, now.AddMinutes(16)));
    }
}
