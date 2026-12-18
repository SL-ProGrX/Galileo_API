using Microsoft.AspNetCore.Mvc;
using Galileo.BusinessLogic;
using Galileo.DataBaseTier;
using Galileo.Models.ERROR;
using Galileo.Models.Security;
using Microsoft.AspNetCore.Authorization;
using Galileo.Models.Auth;
using System.Security.Claims;

namespace Galileo.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class ParametrosController : ControllerBase
    {
        private readonly IConfiguration _config;

        public ParametrosController(IConfiguration config)
        {
            _config = config;
        }

        [HttpGet("Parametros_Obtener")]
        public ParametrosDto Parametros_Obtener()
        {
            return new ParametrosBL(_config).Parametros_Obtener();
        }

        [HttpPost("Parametros2FA_Actualizar")]
        [ValidateAntiForgeryToken]
        public ActionResult<ErrorDto> Parametros2FA_Actualizar(Parametros2FaRequest request)
        {
            var actor = User.FindFirst("UserName")?.Value ?? User.FindFirst(ClaimTypes.Name)?.Value;
            if (string.IsNullOrWhiteSpace(actor) ||
                !string.Equals(User.FindFirst("app")?.Value, AuthApplications.SSecurity, StringComparison.OrdinalIgnoreCase))
                return Forbid();
            try
            {
                if (!new SeguridadPortalDb(_config).Sys_Portal_Admin_Valid(actor)) return Forbid();
            }
            catch (Microsoft.Data.SqlClient.SqlException)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable,
                    new { message = "No fue posible validar los permisos para actualizar el 2FA." });
            }
            if (request.TFA_IND is null && request.TFA_METODO is null && request.APP_HABILITADA is null)
                return BadRequest(new { message = "No se indicó ningún parámetro para actualizar." });
            if (request.TFA_METODO is not null && !Metodo2FaValido(request.TFA_METODO))
                return BadRequest(new { message = "El método global de 2FA debe ser MAIL o APP." });
            if (request.TFA_METODO is not null) request.TFA_METODO = request.TFA_METODO.Trim().ToUpperInvariant();
            return Ok(new ParametrosDB(_config).Parametros2FaActualizar(request, actor.Trim()));
        }


        [HttpPost("Parametros_Insertar")]
        [ValidateAntiForgeryToken]
        public ActionResult<ErrorDto> Parametros_Insertar(ParametrosDto request)
        {
            var actor = User.FindFirst("UserName")?.Value ?? User.FindFirst(ClaimTypes.Name)?.Value;
            if (string.IsNullOrWhiteSpace(actor) ||
                !string.Equals(User.FindFirst("app")?.Value, AuthApplications.SSecurity, StringComparison.OrdinalIgnoreCase))
                return Forbid();

            if (!new SeguridadPortalDb(_config).Sys_Portal_Admin_Valid(actor))
                return Forbid();

            if (request.TFA_IND is null || !Metodo2FaValido(request.TFA_METODO))
                return BadRequest(new { message = "El método global de 2FA debe ser MAIL o APP." });

            request.TFA_METODO = request.TFA_METODO!.Trim().ToUpperInvariant();
            return Ok(new ParametrosBL(_config).Parametros_Insertar(request, actor.Trim()));
        }

        private static bool Metodo2FaValido(string? metodo) =>
            string.Equals(metodo?.Trim(), "MAIL", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(metodo?.Trim(), "APP", StringComparison.OrdinalIgnoreCase);
    }
}
