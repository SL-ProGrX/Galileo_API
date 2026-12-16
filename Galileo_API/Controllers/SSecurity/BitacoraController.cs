using Microsoft.AspNetCore.Mvc;
using Galileo.BusinessLogic;
using Galileo.Models.Security;
using Microsoft.AspNetCore.Authorization;
using Galileo.DataBaseTier;
using Galileo.Models.Auth;
using System.Security.Claims;

namespace Galileo.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class BitacoraController : ControllerBase
    {
        private readonly IConfiguration _config;

        public BitacoraController(IConfiguration config)
        {
            _config = config;
        }

        [HttpPost("BitacoraObtener")]
        [ValidateAntiForgeryToken]
        [Authorize]
        public List<BitacoraResultDto> BitacoraObtener(BitacoraRequestDto bitacoraRequestDto)
        {
            return new BitacoraBL(_config).BitacoraObtener(bitacoraRequestDto);
        }

        [HttpPost("BitacoraGlobalObtener")]
        [ValidateAntiForgeryToken]
        [Authorize]
        public ActionResult<List<BitacoraResultDto>> BitacoraGlobalObtener(BitacoraRequestDto bitacoraRequestDto)
        {
            var usuario = User.FindFirst("UserName")?.Value ?? User.FindFirst(ClaimTypes.Name)?.Value;
            var esSSecurity = string.Equals(User.FindFirst("app")?.Value, AuthApplications.SSecurity, StringComparison.OrdinalIgnoreCase);
            if (!esSSecurity || string.IsNullOrWhiteSpace(usuario) ||
                !new SeguridadPortalDb(_config).Sys_Portal_Admin_Valid(usuario))
                return Forbid();

            return Ok(new BitacoraBL(_config).BitacoraGlobalObtener(bitacoraRequestDto));
        }

        [HttpGet("ModulosObtener")]
        [Authorize]
        public List<ModuloDto> ModulosObtener()
        {
            return new BitacoraBL(_config).ModulosObtener();
        }
    }
}
