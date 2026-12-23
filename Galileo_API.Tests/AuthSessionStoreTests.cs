using Galileo.BusinessLogic;
using Galileo.Models;
using Galileo.Models.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using Galileo.BusinessLogic.Auth;
using Galileo.DataBaseTier.Auth;
using Galileo.Controllers;
using Galileo.Models.Auth;
using Galileo_API.Filters;
using Galileo.DataBaseTier;
using Galileo_API.Controllers.ProGrX.Cajas;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Core.Infrastructure;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Galileo_API.Tests;

public sealed class AuthSessionStoreTests
{
    private static AuthUserDto User => new() { UserId = 7, Usuario = "tester", Nombre = "Test User" };

    [Theory]
    [InlineData(AuthApplications.Galileo, AuthApplications.SSecurity)]
    [InlineData(AuthApplications.SSecurity, AuthApplications.Galileo)]
    public void Enrollment_challenge_cannot_be_used_by_another_application(string application, string otherApplication)
    {
        var store = new AuthSessionStore();
        var challenge = store.CreateChallenge(User, application, new[] { "APP" }, "appEnrollment");

        Assert.False(store.TryGetChallenge(challenge.Token, otherApplication, out _));
        Assert.False(store.TryConsumeChallenge(challenge.Token, otherApplication, out _));
        Assert.True(store.TryGetChallenge(challenge.Token, application, out var found));
        Assert.Equal("appEnrollment", found.Purpose);
        Assert.True(store.TryConsumeChallenge(challenge.Token, application, out _));
        Assert.False(store.TryConsumeChallenge(challenge.Token, application, out _));
    }

    [Fact]
    public void Refresh_token_can_be_rotated_only_once()
    {
        var store = new AuthSessionStore();
        var session = store.CreateSession(User, AuthApplications.Galileo, TimeSpan.FromMinutes(5), "password");

        var first = store.TryRotateRefreshToken(session.RefreshToken, AuthApplications.Galileo, out _, out var replacement);
        var second = store.TryRotateRefreshToken(session.RefreshToken, AuthApplications.Galileo, out _, out _);

        Assert.True(first);
        Assert.False(string.IsNullOrWhiteSpace(replacement));
        Assert.False(second);
    }

    [Fact]
    public void Refresh_token_is_bound_to_the_application()
    {
        var store = new AuthSessionStore();
        var session = store.CreateSession(User, AuthApplications.Galileo, TimeSpan.FromMinutes(5), "password");

        var rotated = store.TryRotateRefreshToken(session.RefreshToken, AuthApplications.SSecurity, out _, out _);

        Assert.False(rotated);
    }

    [Fact]
    public void Restart_does_not_retain_the_process_local_session()
    {
        var runningApi = new AuthSessionStore();
        var session = runningApi.CreateSession(User, AuthApplications.Galileo, TimeSpan.FromMinutes(5), "password");

        var restartedApi = new AuthSessionStore();

        Assert.False(restartedApi.TryRotateRefreshToken(session.RefreshToken, AuthApplications.Galileo, out _, out _));
    }

    [Fact]
    public void Separate_instances_do_not_share_the_process_local_session()
    {
        var instanceA = new AuthSessionStore();
        var session = instanceA.CreateSession(User, AuthApplications.Galileo, TimeSpan.FromMinutes(5), "password");
        var instanceB = new AuthSessionStore();

        Assert.False(instanceB.TryRotateRefreshToken(session.RefreshToken, AuthApplications.Galileo, out _, out _));
    }

    [Fact]
    public void Default_configuration_keeps_the_existing_memory_store()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var store = new AuthSessionStore(configuration);
        var session = store.CreateSession(User, AuthApplications.Galileo, TimeSpan.FromMinutes(5), "password");

        Assert.True(store.IsSessionActive(session.SessionId));
    }

    [Fact]
    public void Unknown_store_configuration_fails_instead_of_silently_using_memory()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["AuthSessions:Store"] = "Unknown" }).Build();

        Assert.Throws<InvalidOperationException>(() => new AuthSessionStore(configuration));
    }

    [Fact]
    public void Sql_store_rejects_nonpositive_idle_limit()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnString"] = "Server=localhost;Database=test;Integrated Security=true",
                ["AuthSessions:IdleMinutes"] = "0",
            }).Build();

        Assert.Throws<InvalidOperationException>(() => new SqlAuthSessionRepository(configuration));
    }

    [Fact]
    public void Global_session_listing_fails_closed_without_sql_persistence()
    {
        var store = new AuthSessionStore();

        var error = Assert.Throws<InvalidOperationException>(() =>
            store.ListAllSessions(new AdminSessionQueryDto(), "current-session"));

        Assert.Contains("AuthSessions:Store=Sql", error.Message);
    }

    [Fact]
    public void Global_session_revocation_fails_closed_without_sql_persistence()
    {
        var store = new AuthSessionStore();

        var error = Assert.Throws<InvalidOperationException>(() =>
            store.RevokeAllSession("other-session", AuthApplications.SSecurity, 7, "admin", "security review"));

        Assert.Contains("AuthSessions:Store=Sql", error.Message);
    }
}

public sealed class AuthSessionDtoSerializationTests
{
    [Theory]
    [InlineData(typeof(UserSessionDto), false)]
    [InlineData(typeof(AdminAuthSessionDto), true)]
    public void Session_response_preserves_flat_json_contract(Type responseType, bool includeAdminDetails)
    {
        var expected = JsonNode.Parse("""
            {
                "sessionId": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                "authenticationMethod": "password",
                "browserName": "Firefox",
                "browserVersion": "158.0",
                "operatingSystem": "macOS",
                "operatingSystemVersion": "10",
                "deviceType": "Computadora",
                "clientIpAddress": "127.0.0.1",
                "createdAtUtc": "2026-10-22T12:00:00Z",
                "lastActivityAtUtc": "2026-10-22T12:05:00Z",
                "refreshExpiresAtUtc": "2026-10-29T12:00:00Z",
                "idleExpiresAtUtc": "2026-10-22T12:35:00Z",
                "absoluteExpiresAtUtc": "2026-10-22T20:00:00Z",
                "isCurrent": false
            }
            """)!.AsObject();

        if (includeAdminDetails)
        {
            expected["userId"] = 7;
            expected["userName"] = "tester";
            expected["displayName"] = "Test User";
            expected["application"] = AuthApplications.Galileo;
            expected["revokedAtUtc"] = "2026-10-22T12:10:00Z";
            expected["revocationReason"] = AuthSessionEndReasons.AdminRevoked;
            expected["adminRevocationReason"] = "Solicitud de seguridad";
            expected["revokedByUserName"] = "admin";
            expected["status"] = "revoked";
        }

        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var session = JsonSerializer.Deserialize(expected.ToJsonString(), responseType, options);
        var actual = JsonSerializer.SerializeToNode(session, responseType, options);

        Assert.True(JsonNode.DeepEquals(expected, actual), actual?.ToJsonString());
    }
}

public sealed class AuthControllerCookieTests
{
    [Theory]
    [InlineData("", "/api/Auth")]
    [InlineData("/Galileo_API", "/Galileo_API/api/Auth")]
    public void Logout_cookie_path_includes_iis_application_path(string pathBase, string expectedPath)
    {
        var originalSigningKey = Environment.GetEnvironmentVariable("Jwt__Secret");
        Environment.SetEnvironmentVariable("Jwt__Secret", new string('t', 64));

        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:Issuer"] = "tests",
                    ["Jwt:Audience"] = "tests",
                })
                .Build();
            var auth = new AuthBL(
                configuration,
                new AccessTokenService(configuration),
                new AuthSessionStore(configuration));
            var controller = new AuthController(auth, configuration)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext(),
                },
            };
            controller.HttpContext.Request.PathBase = new PathString(pathBase);

            var result = controller.Logout("galileo");

            Assert.IsType<NoContentResult>(result);
            Assert.Contains(
                controller.HttpContext.Response.Headers.SetCookie,
                cookie => cookie is not null &&
                    cookie.Contains($"Path={expectedPath}", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Environment.SetEnvironmentVariable("Jwt__Secret", originalSigningKey);
        }
    }

    [Fact]
    public void Galileo_token_cannot_use_global_ssecurity_session_list()
    {
        var originalSigningKey = Environment.GetEnvironmentVariable("Jwt__Secret");
        Environment.SetEnvironmentVariable("Jwt__Secret", new string('g', 64));

        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:Issuer"] = "tests",
                    ["Jwt:Audience"] = "tests",
                })
                .Build();
            var auth = new AuthBL(
                configuration,
                new AccessTokenService(configuration),
                new AuthSessionStore(configuration));
            var controller = new AuthController(auth, configuration)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext
                    {
                        User = new ClaimsPrincipal(new ClaimsIdentity(
                        [
                            new Claim(ClaimTypes.NameIdentifier, "7"),
                            new Claim("UserName", "tester"),
                            new Claim("sid", new string('a', 32)),
                            new Claim("app", AuthApplications.Galileo),
                        ], "test")),
                    },
                },
            };

            var result = controller.GetAllSessions(new AdminSessionQueryDto());

            Assert.IsType<ForbidResult>(result.Result);
        }
        finally
        {
            Environment.SetEnvironmentVariable("Jwt__Secret", originalSigningKey);
        }
    }
}

public sealed class CsrfOriginValidationFilterTests
{
    [Fact]
    public async Task Rejects_state_changing_request_from_untrusted_origin()
    {
        var (context, nextCalled) = await RunFilter("POST", "https://attacker.example", null);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<StatusCodeResult>(context.Result).StatusCode);
    }

    [Fact]
    public async Task Allows_state_changing_request_from_configured_origin()
    {
        var (context, nextCalled) = await RunFilter("POST", "https://www.progrxweb.com", null);

        Assert.True(nextCalled);
        Assert.Null(context.Result);
    }

    [Fact]
    public async Task Rejects_cross_site_fetch_without_origin_header()
    {
        var (context, nextCalled) = await RunFilter("DELETE", null, "cross-site");

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<StatusCodeResult>(context.Result).StatusCode);
    }

    [Fact]
    public async Task Allows_non_browser_request_without_origin_metadata()
    {
        var (context, nextCalled) = await RunFilter("PUT", null, null);

        Assert.True(nextCalled);
        Assert.Null(context.Result);
    }

    [Fact]
    public async Task Does_not_block_safe_get_from_untrusted_origin()
    {
        var (context, nextCalled) = await RunFilter("GET", "https://attacker.example", null);

        Assert.True(nextCalled);
        Assert.Null(context.Result);
    }

    private static async Task<(ActionExecutingContext Context, bool NextCalled)> RunFilter(
        string method,
        string? origin,
        string? fetchSite)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Method = method;
        if (origin is not null)
        {
            httpContext.Request.Headers.Origin = origin;
        }

        if (fetchSite is not null)
        {
            httpContext.Request.Headers["Sec-Fetch-Site"] = fetchSite;
        }

        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var context = new ActionExecutingContext(
            actionContext,
            new List<IFilterMetadata>(),
            new Dictionary<string, object?>(),
            new object());
        var filter = new CsrfOriginValidationFilter(new TestWebHostEnvironment());
        var nextCalled = false;

        await filter.OnActionExecutionAsync(context, () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(
                actionContext,
                new List<IFilterMetadata>(),
                new object()));
        });

        return (context, nextCalled);
    }

    private sealed class TestWebHostEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Galileo_API.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = string.Empty;
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

public sealed class AntiforgeryFailureDetailsFilterTests
{
    [Fact]
    public void Runs_before_the_api_controller_generic_client_error_filter()
    {
        Assert.True(AntiforgeryFailureDetailsFilter.FilterOrder < -2000);
    }

    [Fact]
    public async Task Adds_actionable_problem_details_to_antiforgery_failures()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.TraceIdentifier = "test-trace";
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var filters = new List<IFilterMetadata>();
        var failure = new FailedAntiforgeryResult();
        var context = new ResultExecutingContext(actionContext, filters, failure, new object());
        var filter = new AntiforgeryFailureDetailsFilter();

        await filter.OnResultExecutionAsync(context, () => Task.FromResult(
            new ResultExecutedContext(actionContext, filters, context.Result, context.Controller)));

        var result = Assert.IsType<ObjectResult>(context.Result);
        var problem = Assert.IsType<ProblemDetails>(result.Value);
        Assert.Equal(StatusCodes.Status400BadRequest, result.StatusCode);
        Assert.Contains("token anti-CSRF", problem.Detail);
        Assert.Equal("test-trace", problem.Extensions["traceId"]);
    }

    [Fact]
    public async Task Leaves_other_bad_requests_unchanged()
    {
        var httpContext = new DefaultHttpContext();
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var filters = new List<IFilterMetadata>();
        var originalResult = new BadRequestResult();
        var context = new ResultExecutingContext(actionContext, filters, originalResult, new object());
        var filter = new AntiforgeryFailureDetailsFilter();

        await filter.OnResultExecutionAsync(context, () => Task.FromResult(
            new ResultExecutedContext(actionContext, filters, context.Result, context.Controller)));

        Assert.Same(originalResult, context.Result);
    }

    private sealed class FailedAntiforgeryResult : IActionResult, IAntiforgeryValidationFailedResult
    {
        public Task ExecuteResultAsync(ActionContext context) => Task.CompletedTask;
    }
}

public sealed class EmpresaAccessFilterTests
{
    [Fact]
    public async Task CajasRoeImprime_uses_existing_company_filter_and_client_query_name()
    {
        var method = typeof(FrmCajasRoeController).GetMethod("Cajas_Roe_spImprime_Ejecutar")!;
        var companyParameter = method.GetParameters()[0];

        Assert.Equal("CodEmpresa", companyParameter.Name);

        var context = new ActionExecutingContext(
            new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()),
            new List<IFilterMetadata>(),
            new Dictionary<string, object?> { [companyParameter.Name!] = 42 },
            new object());
        var filter = new EmpresaAccessFilter(new ConfigurationBuilder().Build());
        var actionExecuted = false;

        await filter.OnActionExecutionAsync(context, () =>
        {
            actionExecuted = true;
            return Task.FromResult(new ActionExecutedContext(context, new List<IFilterMetadata>(), new object()));
        });

        Assert.IsType<UnauthorizedResult>(context.Result);
        Assert.False(actionExecuted);
    }
}

public sealed class EmpresaSelectionAuthorizationTests
{
    [Fact]
    public void Security_company_list_rejects_a_different_user()
    {
        var controller = new FrmPgxClientesClasificaController(new ConfigurationBuilder().Build())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim("UserName", "pedro") }, "test"));

        var result = controller.Cliente_Selecciona_ObtenerTodos("maria");

        Assert.IsType<ForbidResult>(result.Result);
    }
}

public sealed class DepartamentosTests
{
    private static IConfiguration Configuration() => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnString"] = "Server=localhost;Database=test;Integrated Security=true"
        }).Build();

    [Fact]
    public void DepartmentValidationNormalizesInputBeforePersistence()
    {
        var request = new DepartamentoRequest { Cod_Departamento = "  FIN  ", Descripcion = "  Finanzas  ", Activo = 1 };

        Assert.Null(FrmUsDepartamentosBl.Validar(request));
        Assert.Equal("FIN", request.Cod_Departamento);
        Assert.Equal("Finanzas", request.Descripcion);
    }

    [Theory]
    [InlineData("", "Finanzas", 1)]
    [InlineData("12345678901", "Finanzas", 1)]
    [InlineData("FIN", "   ", 1)]
    [InlineData("FIN", "Finanzas", 2)]
    public void InvalidDepartmentIsRejected(string code, string description, short active)
    {
        Assert.NotNull(FrmUsDepartamentosBl.Validar(new DepartamentoRequest
        {
            Cod_Departamento = code, Descripcion = description, Activo = active
        }));
    }

    [Fact]
    public void DefaultDepartmentCannotBeDeletedOrInactivated()
    {
        var service = new FrmUsDepartamentosBl(Configuration());

        Assert.Equal(-1, service.Departamento_Eliminar(" 00 ").Code);
        Assert.Equal(-1, service.Departamento_Guardar(new DepartamentoRequest
        {
            Cod_Departamento = "00", Descripcion = "No Indica", Activo = 0
        }, "Admin", false).Code);
    }

    [Theory]
    [InlineData(null, "ssecurity")]
    [InlineData("Admin", "galileo")]
    public void DepartmentMaintenanceRejectsMissingOrWrongApplicationIdentity(string? userName, string application)
    {
        var controller = new FrmUsDepartamentosController(Configuration(), NullLogger<FrmUsDepartamentosController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext() }
        };
        var claims = new List<Claim> { new("app", application) };
        if (userName is not null)
            claims.Add(new Claim("UserName", userName));
        controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));

        Assert.IsType<ForbidResult>(controller.Departamento_ObtenerTodos().Result);
    }

    [Fact]
    public void OlderUserPayloadCanOmitDepartment()
    {
        var user = System.Text.Json.JsonSerializer.Deserialize<UsuarioModel>("{\"UserName\":\"legacy\"}");

        Assert.NotNull(user);
        Assert.Null(user.CodDepartamento);
    }

}

public sealed class MfaPolicyTests
{
    [Theory]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void Only_portal_admin_can_edit_individual_policy_when_global_is_disabled(
        bool isPortalAdmin,
        bool globalEnabled,
        bool expected)
    {
        Assert.Equal(expected, MfaPolicy.CanEditIndividual(isPortalAdmin, globalEnabled));
    }

    [Fact]
    public void Global_policy_requires_its_method_even_when_user_has_mfa_disabled()
    {
        var user = new TfaData { tfa_ind = false, tfa_metodo = "APP", email = "test@example.test" };
        var global = new ParametrosDto { TFA_IND = true, TFA_METODO = "MAIL" };

        var effective = MfaPolicy.ApplyGlobal(user, global);

        Assert.True(effective.tfa_ind);
        Assert.Equal("MAIL", effective.tfa_metodo);
        Assert.Equal("test@example.test", effective.email);
    }

    [Theory]
    [InlineData(true, "MAIL")]
    [InlineData(false, "APP")]
    public void Disabled_global_policy_preserves_user_settings(bool enabled, string method)
    {
        var user = new TfaData { tfa_ind = enabled, tfa_metodo = method };
        var global = new ParametrosDto { TFA_IND = false, TFA_METODO = "MAIL" };

        var effective = MfaPolicy.ApplyGlobal(user, global);

        Assert.Equal(enabled, effective.tfa_ind);
        Assert.Equal(method, effective.tfa_metodo);
    }
}

public sealed class GlobalAuditAuthorizationTests
{
    [Theory]
    [InlineData("galileo")]
    [InlineData("")]
    public void Global_audit_rejects_sessions_from_other_applications(string application)
    {
        var configuration = new ConfigurationBuilder().Build();
        var controller = new BitacoraController(configuration)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim("UserName", "tester"),
                        new Claim("app", application),
                    }, "test")),
                },
            },
        };

        var result = controller.BitacoraGlobalObtener(new BitacoraRequestDto());

        Assert.IsType<ForbidResult>(result.Result);
    }
}
