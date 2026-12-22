using Galileo.BusinessLogic.Auth;
using Galileo.DataBaseTier;
using Galileo.DataBaseTier.Auth;
using Galileo.Models;
using Galileo.Models.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.SqlClient;
using System.Security.Cryptography;

namespace Galileo.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
[EnableRateLimiting("auth")]
public sealed class AuthenticatorController : ControllerBase
{
    private readonly IConfiguration configuration;
    private readonly AuthenticatorEmailChallenges challenges;
    private readonly AuthenticatorRepository repository;

    public AuthenticatorController(IConfiguration configuration, AuthenticatorEmailChallenges challenges)
    {
        this.configuration = configuration;
        this.challenges = challenges;
        repository = new AuthenticatorRepository(configuration);
    }

    [HttpGet("Status")]
    [ProducesResponseType(typeof(AuthenticatorStatusResponse), StatusCodes.Status200OK)]
    public IActionResult Status()
    {
        if (!TrySelfIdentity(out var userId, out _, out _)) return Forbid();
        try
        {
            var enabled = repository.AppPermitida();
            Response.Headers.CacheControl = "no-store";
            if (!enabled) return Ok(new AuthenticatorStatusResponse(false, false));
            return Ok(new AuthenticatorStatusResponse(true, repository.IsEnrolled(userId)));
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException)
        {
            return StatusCode(503, new { message = "No fue posible consultar la configuración de autenticación." });
        }
    }

    [HttpGet("Status/{userId:int}")]
    [ProducesResponseType(typeof(AuthenticatorUserStatusResponse), StatusCodes.Status200OK)]
    public IActionResult UserStatus(int userId)
    {
        if (!TryIdentity(out _, out _, out var actor)) return Forbid();
        if (userId <= 0) return BadRequest();
        try
        {
            if (!new SeguridadPortalDb(configuration).Sys_Portal_Admin_Valid(actor)) return Forbid();
            Response.Headers.CacheControl = "no-store";
            return Ok(new AuthenticatorUserStatusResponse(repository.IsEnrolled(userId)));
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException)
        {
            return StatusCode(503, new { message = "No fue posible consultar la vinculación." });
        }
    }

    [HttpPost("Email")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SendEmail()
    {
        if (!TrySelfIdentity(out var userId, out var sessionId, out var username)) return Forbid();
        AuthenticatorEmailChallenges.StartResult? start = null;
        try
        {
            if (!repository.AppPermitida()) return NotFound();
            if (configuration["AppSettings:EnviaEmail"] != "Y") return StatusCode(503);
            if (repository.IsEnrolled(userId)) return Conflict(new { message = "La app ya está vinculada." });
            var email = await repository.ObtenerCorreoAsync(userId, username);
            if (string.IsNullOrWhiteSpace(email)) return BadRequest(new { message = "No hay un correo registrado para el usuario." });
            start = challenges.StartWithWait(userId, sessionId, DateTime.UtcNow);
            var code = start.Code;
            if (code is null) return StatusCode(429, new { message = "Espere antes de solicitar otro código." });
            var sent = await new LogonDB(configuration).TfaCodigoEmail_Enviar(
                new TfaDatosCorreo { email = email, codigo = code },
                string.Equals(User.FindFirst("app")?.Value, AuthApplications.Galileo, StringComparison.OrdinalIgnoreCase)
                    ? "Galileo" : "SSecurity", vinculacion: true);
            if (sent.Code != 0 && start.ExpiresUtc is DateTime expiresUtc)
                challenges.ReleaseFailedSend(userId, sessionId, code, expiresUtc, DateTime.UtcNow);
            return sent.Code == 0 ? NoContent() : StatusCode(503, new { message = "No fue posible enviar el código." });
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException)
        {
            ReleaseFailedEmailSend(userId, sessionId, start);
            return StatusCode(503, new { message = "No fue posible iniciar la vinculación." });
        }
    }

    private void ReleaseFailedEmailSend(int userId, string sessionId, AuthenticatorEmailChallenges.StartResult? start)
    {
        if (start?.Code is not string code || start.ExpiresUtc is not DateTime expiresUtc) return;
        try
        {
            challenges.ReleaseFailedSend(userId, sessionId, code, expiresUtc, DateTime.UtcNow);
        }
        catch (Exception cleanupException) when (cleanupException is SqlException or InvalidOperationException)
        {
            // El almacenamiento compartido no está disponible; se conserva el error de servicio.
        }
    }

    [HttpPost("Begin")]
    [ValidateAntiForgeryToken]
    [ProducesResponseType(typeof(AuthenticatorEnrollmentResponse), StatusCodes.Status200OK)]
    public IActionResult Begin([FromBody] AuthenticatorCodeRequest request)
    {
        if (!TrySelfIdentity(out var userId, out var sessionId, out var username)) return Forbid();
        if (request is null) return BadRequest();
        try
        {
            if (!repository.AppPermitida()) return NotFound();
            if (!challenges.Verify(userId, sessionId, request.Code ?? "", DateTime.UtcNow))
                return BadRequest(new { message = "El código no es válido o venció." });
            var secret = repository.BeginEnrollment(userId);
            try
            {
                var provision = TotpProvisioning.Create(secret, username);
                Response.Headers.CacheControl = "no-store";
                Response.Headers.Pragma = "no-cache";
                return Ok(new AuthenticatorEnrollmentResponse(provision.Secret, provision.Uri));
            }
            finally { CryptographicOperations.ZeroMemory(secret); }
        }
        catch (AuthenticatorEnrollmentLockedException)
        {
            challenges.RevokeGrant(userId);
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { message = "La vinculación está bloqueada temporalmente. Inténtelo de nuevo más tarde." });
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException or CryptographicException)
        {
            challenges.RevokeGrant(userId);
            return StatusCode(503, new { message = "No fue posible iniciar la vinculación." });
        }
    }

    [HttpPost("Confirm")]
    [ValidateAntiForgeryToken]
    public IActionResult Confirm([FromBody] AuthenticatorCodeRequest request)
    {
        if (!TrySelfIdentity(out var userId, out var sessionId, out _)) return Forbid();
        if (request is null) return BadRequest();
        try
        {
            if (!repository.AppPermitida()) return NotFound();
            if (!challenges.CanConfirm(userId, sessionId, DateTime.UtcNow)) return Forbid();
            var confirmation = repository.ConfirmEnrollment(userId, request.Code ?? "");
            if (confirmation.LockedUntilUtc is DateTime lockedUntil && lockedUntil > DateTime.UtcNow)
                return StatusCode(StatusCodes.Status429TooManyRequests,
                    new { message = "La verificación está bloqueada temporalmente. Inténtelo de nuevo más tarde." });
            if (!confirmation.Valid)
                return BadRequest(new { message = "El código no es válido o venció." });
            challenges.RevokeGrant(userId);
            return NoContent();
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException or CryptographicException)
        {
            return StatusCode(503, new { message = "No fue posible confirmar la vinculación." });
        }
    }

    [HttpPost("Reset/{userId:int}")]
    [ValidateAntiForgeryToken]
    public IActionResult Reset(int userId)
    {
        if (!TryIdentity(out _, out _, out var actor)) return Forbid();
        if (userId <= 0) return BadRequest();
        try
        {
            if (!new SeguridadPortalDb(configuration).Sys_Portal_Admin_Valid(actor)) return Forbid();
            if (!repository.Reset(userId, actor)) return NotFound(new { message = "El usuario no tiene una app vinculada o pendiente." });
            challenges.Clear(userId);
            return NoContent();
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException)
        {
            return StatusCode(503, new { message = "No fue posible restablecer la aplicación autenticadora." });
        }
    }

    private bool TryIdentity(out int userId, out string sessionId, out string username)
    {
        return TrySelfIdentity(out userId, out sessionId, out username) &&
            string.Equals(User.FindFirst("app")?.Value, AuthApplications.SSecurity, StringComparison.OrdinalIgnoreCase);
    }

    private bool TrySelfIdentity(out int userId, out string sessionId, out string username)
    {
        sessionId = User.FindFirst("sid")?.Value ?? "";
        username = User.FindFirst("UserName")?.Value ?? "";
        var application = User.FindFirst("app")?.Value;
        return int.TryParse(User.FindFirst("UserId")?.Value, out userId) && userId > 0 &&
            !string.IsNullOrWhiteSpace(sessionId) && !string.IsNullOrWhiteSpace(username) &&
            (string.Equals(application, AuthApplications.SSecurity, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(application, AuthApplications.Galileo, StringComparison.OrdinalIgnoreCase));
    }

}

public sealed class AuthenticatorCodeRequest
{
    public string? Code { get; set; }
}
