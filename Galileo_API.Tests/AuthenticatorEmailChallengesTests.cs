using Galileo.BusinessLogic.Auth;
using Xunit;

namespace Galileo_API.Tests;

public class AuthenticatorEmailChallengesTests
{
    [Theory]
    [InlineData("Galileo", false, "Galileo | Inicio de sesión", "Código para iniciar sesión", "#244d78")]
    [InlineData("Galileo", true, "Galileo | Vincular app", "Vincular aplicación autenticadora", "#244d78")]
    [InlineData("SSecurity", false, "SSecurity | Inicio de sesión", "Código para iniciar sesión", "#8a4b09")]
    [InlineData("SSecurity", true, "SSecurity | Vincular app", "Vincular aplicación autenticadora", "#8a4b09")]
    public void EmailIdentifiesApplicationAndPurpose(string application, bool enrollment,
        string subject, string title, string color)
    {
        var method = typeof(Galileo.DataBaseTier.LogonDB).GetMethod("CrearCorreo2FA",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        var request = Assert.IsType<Galileo.Models.EmailRequest>(method.Invoke(null, new object[]
        {
            new Galileo.Models.TfaDatosCorreo { email = "prueba@example.com", codigo = "123456" },
            application,
            enrollment,
        }));

        Assert.Equal(subject, request.Subject);
        Assert.Contains(title, request.Body);
        Assert.Contains(application, request.Body);
        Assert.Contains(color, request.Body);
        Assert.Contains("123456", request.Body);
        Assert.DoesNotContain("123456", request.Subject);
    }

    [Fact]
    public void ExpiredUnusedChallengesAreRemovedWithoutResettingFailuresOrLocks()
    {
        var store = new AuthenticatorEmailChallenges();
        var now = DateTime.UtcNow;
        var unused = store.StartWithWait(1, "session-1", now);
        var failed = store.StartWithWait(2, "session-2", now);
        var locked = store.StartWithWait(3, "session-3", now);
        var wrong = failed.Code == "000000" ? "000001" : "000000";
        Assert.False(store.Verify(2, "session-2", wrong, now));
        wrong = locked.Code == "000000" ? "000001" : "000000";
        for (var i = 0; i < 5; i++) Assert.False(store.Verify(3, "session-3", wrong, now));

        store.StartWithWait(4, "session-4", now.AddMinutes(6));

        var field = typeof(AuthenticatorEmailChallenges).GetField("memory",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var state = Assert.IsType<AuthenticatorEmailChallenges.EmailStorage>(field.GetValue(store));
        Assert.NotNull(unused.Code);
        Assert.False(state.Challenges.ContainsKey(1));
        Assert.Equal(1, state.Challenges[2].Attempts);
        Assert.True(state.Challenges[3].LockedUntilUtc > now.AddMinutes(6));
        Assert.Null(store.StartWithWait(3, "session-3", now.AddMinutes(6)).Code);
        Assert.NotNull(store.StartWithWait(2, "session-2", now.AddMinutes(6)).Code);
        Assert.Equal(1, state.Challenges[2].Attempts);
    }

    [Theory]
    [InlineData("Galileo")]
    [InlineData("SSecurity")]
    public void AuthenticatedApplicationsCanReachOwnAuthenticatorStatus(string application)
    {
        var controller = ControllerFor(application);
        var result = controller.Status();
        var unavailable = Assert.IsType<Microsoft.AspNetCore.Mvc.ObjectResult>(result);
        Assert.Equal(503, unavailable.StatusCode);
    }

    [Theory]
    [InlineData("Other", "1", "session", "user")]
    [InlineData("Galileo", "0", "session", "user")]
    [InlineData("Galileo", "1", "", "user")]
    [InlineData("Galileo", "1", "session", "")]
    public void OwnAuthenticatorStatusRequiresTrustedIdentityClaims(string app, string userId, string sessionId, string userName)
    {
        var controller = ControllerFor(app, userId, sessionId, userName);
        Assert.IsType<Microsoft.AspNetCore.Mvc.ForbidResult>(controller.Status());
    }

    [Fact]
    public void GalileoCannotUseAdministrativeAuthenticatorEndpoints()
    {
        var controller = ControllerFor("Galileo");
        Assert.IsType<Microsoft.AspNetCore.Mvc.ForbidResult>(controller.UserStatus(2));
        Assert.IsType<Microsoft.AspNetCore.Mvc.ForbidResult>(controller.Reset(2));
    }

    private static Galileo.Controllers.AuthenticatorController ControllerFor(
        string app, string userId = "1", string sessionId = "session", string userName = "user")
    {
        var configuration = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();
        var identity = new System.Security.Claims.ClaimsIdentity(new[]
        {
            new System.Security.Claims.Claim("app", app),
            new System.Security.Claims.Claim("UserId", userId),
            new System.Security.Claims.Claim("sid", sessionId),
            new System.Security.Claims.Claim("UserName", userName),
        }, "test");
        return new Galileo.Controllers.AuthenticatorController(configuration, new AuthenticatorEmailChallenges())
        {
            ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext
            {
                HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext
                {
                    User = new System.Security.Claims.ClaimsPrincipal(identity),
                },
            },
        };
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("SMS", false)]
    [InlineData("MAIL", true)]
    [InlineData(" app ", true)]
    public void UserMethodMustBeSupported(string? method, bool valid)
    {
        Assert.Equal(valid, MfaPolicy.EsMetodoValido(method));
    }

    [Fact]
    public void FailedSendAllowsRetryWithoutResettingAttempts()
    {
        var store = new AuthenticatorEmailChallenges();
        var now = DateTime.UtcNow;
        var initial = store.StartWithWait(4, "session-1", now);
        var invalid = initial.Code == "000000" ? "000001" : "000000";
        for (var i = 0; i < 2; i++) Assert.False(store.Verify(4, "session-1", invalid, now));
        var failed = store.StartWithWait(4, "session-1", now.AddMinutes(2));
        store.ReleaseFailedSend(4, "session-1", failed.Code!, failed.ExpiresUtc!.Value, now.AddMinutes(2));
        var retry = store.StartWithWait(4, "session-1", now.AddMinutes(2));
        Assert.NotNull(retry.Code);
        invalid = retry.Code == "000000" ? "000001" : "000000";
        for (var i = 0; i < 3; i++) Assert.False(store.Verify(4, "session-1", invalid, now.AddMinutes(2)));
        Assert.Null(store.StartWithWait(4, "session-1", now.AddMinutes(5)).Code);
    }

    [Fact]
    public void DelayedFailureDoesNotInvalidateNewerCode()
    {
        var store = new AuthenticatorEmailChallenges();
        var now = DateTime.UtcNow;
        var first = store.StartWithWait(4, "session-1", now);
        var second = store.StartWithWait(4, "session-1", now.AddMinutes(2));
        store.ReleaseFailedSend(4, "session-1", first.Code!, first.ExpiresUtc!.Value, now.AddMinutes(2));
        Assert.True(store.Verify(4, "session-1", second.Code!, now.AddMinutes(2)));
    }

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
    public void WaitTimeReflectsActiveCodeAndDoesNotInvalidateIt()
    {
        var store = new AuthenticatorEmailChallenges();
        var now = DateTime.UtcNow;
        var code = store.Start(4, "session-1", now)!;
        var result = store.StartWithWait(4, "session-2", now.AddMinutes(3));

        Assert.Null(result.Code);
        Assert.Equal(120, result.RetryAfterSeconds);
        Assert.True(store.Verify(4, "session-1", code, now.AddMinutes(3)));
        Assert.Equal(120, store.StartWithWait(4, "session-2", now.AddMinutes(6)).RetryAfterSeconds);
        Assert.NotNull(store.StartWithWait(4, "session-2", now.AddMinutes(8)).Code);
    }

    [Fact]
    public void WaitTimeAccountsForVerificationLock()
    {
        var store = new AuthenticatorEmailChallenges();
        var now = DateTime.UtcNow;
        var code = store.Start(4, "session-1", now)!;
        var invalid = code == "000000" ? "000001" : "000000";
        for (var i = 0; i < 5; i++) Assert.False(store.Verify(4, "session-1", invalid, now));

        Assert.Equal(720, store.StartWithWait(4, "session-2", now.AddMinutes(3)).RetryAfterSeconds);
        Assert.NotNull(store.StartWithWait(4, "session-2", now.AddMinutes(15)).Code);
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
    [Fact]
    public void LoginStateRoundTripsWithoutLosingAttemptsOrMethods()
    {
        var state = new AuthSessionStore.ChallengeStorage();
        state.Items["hash"] = new AuthSessionStore.ChallengeState(
            "token", new Galileo.Models.Auth.AuthUserDto { UserId = 1, Usuario = "prueba" }, "ssecurity",
            new[] { "APP" }, DateTime.UtcNow.AddMinutes(5), "appEnrollment") { Attempts = 2 };
        var restored = System.Text.Json.JsonSerializer.Deserialize<AuthSessionStore.ChallengeStorage>(System.Text.Json.JsonSerializer.Serialize(state));
        Assert.NotNull(restored);
        Assert.Equal(2, restored.Items["hash"].Attempts);
        Assert.Contains("APP", restored.Items["hash"].Methods);
        Assert.Equal("prueba", restored.Items["hash"].User.Usuario);
    }

    [Fact]
    public void EnrollmentStateRoundTripsWithKeyAndLock()
    {
        var state = new AuthenticatorEmailChallenges.EmailStorage();
        var lockUntil = DateTime.UtcNow.AddMinutes(15);
        state.Challenges[1] = new AuthenticatorEmailChallenges.Challenge(
            "session", new byte[] { 1, 2 }, DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow, 4, lockUntil);
        var restored = System.Text.Json.JsonSerializer.Deserialize<AuthenticatorEmailChallenges.EmailStorage>(System.Text.Json.JsonSerializer.Serialize(state));
        Assert.NotNull(restored);
        Assert.Equal(state.HashKey, restored.HashKey);
        Assert.Equal(lockUntil, restored.Challenges[1].LockedUntilUtc);
    }
}
