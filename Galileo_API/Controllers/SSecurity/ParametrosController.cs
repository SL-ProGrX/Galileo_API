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

            if (request.TFA_IND is null || !string.Equals(request.TFA_METODO?.Trim(), "MAIL", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { message = "El único método de 2FA disponible es MAIL." });

            request.TFA_METODO = "MAIL";
            return Ok(new ParametrosBL(_config).Parametros_Insertar(request, actor.Trim()));
        }
    }
}
