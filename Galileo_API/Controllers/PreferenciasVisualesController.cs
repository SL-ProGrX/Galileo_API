using System.Security.Claims;
using Galileo.BusinessLogic;
using Galileo.Models.Auth;
using Galileo.Models.ERROR;
using Galileo.Models.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Galileo.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public sealed class PreferenciasVisualesController : ControllerBase
    {
        private readonly IConfiguration _config;

        public PreferenciasVisualesController(IConfiguration config)
        {
            _config = config;
        }

        [HttpGet("Obtener")]
        public ActionResult<ErrorDto<PreferenciasVisualesDto>> Obtener()
        {
            if (!EsAplicacionGalileo())
            {
                return Forbid();
            }

            var userId = ObtenerUserId();
            if (userId is null)
            {
                return Unauthorized();
            }

            return Ok(new PreferenciasVisualesBL(_config).Obtener(userId.Value));
        }

        [HttpPost("Guardar")]
        [ValidateAntiForgeryToken]
        public ActionResult<ErrorDto> Guardar(
            [FromBody] PreferenciasVisualesDto request)
        {
            if (!EsAplicacionGalileo())
            {
                return Forbid();
            }

            var userId = ObtenerUserId();
            if (userId is null)
            {
                return Unauthorized();
            }

            return Ok(new PreferenciasVisualesBL(_config).Guardar(
                userId.Value,
                request));
        }

        [HttpPost("GuardarInicial")]
        [ValidateAntiForgeryToken]
        public ActionResult<ErrorDto> GuardarInicial([FromBody] PreferenciasVisualesDto request)
        {
            if (!EsAplicacionGalileo())
            {
                return Forbid();
            }

            var userId = ObtenerUserId();
            if (userId is null)
            {
                return Unauthorized();
            }

            return Ok(new PreferenciasVisualesBL(_config).GuardarInicial(userId.Value, request));
        }

        private bool EsAplicacionGalileo()
        {
            return string.Equals(
                User.FindFirst("app")?.Value,
                AuthApplications.Galileo,
                StringComparison.OrdinalIgnoreCase);
        }

        private int? ObtenerUserId()
        {
            var claimUserId = User.FindFirst("UserId")?.Value
                ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            return int.TryParse(claimUserId, out var userId) && userId > 0
                ? userId
                : null;
        }
    }
}
