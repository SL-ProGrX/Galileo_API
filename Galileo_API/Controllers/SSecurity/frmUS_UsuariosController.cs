using Microsoft.AspNetCore.Mvc;
using Galileo.BusinessLogic;
using Galileo.BusinessLogic.Auth;
using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo.Models.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Data.SqlClient;
using Galileo.Models.Auth;
using System.Security.Claims;
using Galileo_API.Extensions;

namespace Galileo.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class FrmUsUsuariosController : ControllerBase
    {
        readonly FrmUsUsuariosBl UsuariosBL;
        private readonly IConfiguration _config;

        public FrmUsUsuariosController(IConfiguration config)
        {
            _config = config;
            UsuariosBL = new FrmUsUsuariosBl(config);
        }


        [HttpPost("UsuarioExiste")]
        [ValidateAntiForgeryToken]
        public ErrorDto<int> UsuarioExiste(string usuario)
        {
            return UsuariosBL.UsuarioExiste(usuario);
        }


        [HttpGet("UsuariosEmpresaObtener")]
        public ErrorDto<List<UsuarioModel>> UsuariosEmpresaObtener(int codEmpresa, bool AdminView, bool DirGlobal)
        {
            return UsuariosBL.UsuariosEmpresaObtener(codEmpresa, AdminView, DirGlobal);
        }


        [HttpGet("UsuariosExplorerObtener")]
        public ErrorDto<List<UsuarioModel>> UsuariosExplorerObtener(int codEmpresa)
        {
            return UsuariosBL.UsuariosExplorerObtener(codEmpresa);
        }

        [HttpGet("ExplorerRootInfoObtener")]
        public ErrorDto<ExplorerRootInfoDto> ExplorerRootInfoObtener(int codEmpresa)
        {
            return UsuariosBL.ExplorerRootInfoObtener(codEmpresa);
        }


        [HttpGet("UsuarioConsultar")]
        public ErrorDto<UsuarioModel?> UsuarioConsultar(string nombreUsuario, int codEmpresa, bool AdminView, bool DirGlobal)
        {
            return UsuariosBL.UsuarioConsultar(nombreUsuario, codEmpresa, AdminView, DirGlobal);
        }


        [HttpPost("Usuario2FaActualizar")]
        [ValidateAntiForgeryToken]
        public ActionResult<ErrorDto<UsuarioModel>> Usuario2FaActualizar(Usuario2FaRequest request)
        {
            var actor = User.FindFirst("UserName")?.Value ?? User.FindFirst(ClaimTypes.Name)?.Value;
            if (string.IsNullOrWhiteSpace(actor) ||
                !string.Equals(User.FindFirst("app")?.Value, AuthApplications.SSecurity, StringComparison.OrdinalIgnoreCase))
                return Forbid();
            if (request.UserId is null or <= 0 || (request.TfaInd is null && request.TfaMetodo is null))
                return BadRequest();
            if (request.TfaMetodo is not null && !MfaPolicy.EsMetodoValido(request.TfaMetodo))
                return BadRequest(new { message = "El método de 2FA debe ser MAIL o APP." });
            try
            {
                if (!new SeguridadPortalBl(_config).EsAdminPortal(actor)) return Forbid();
            }
            catch (Exception ex) when (ex is SqlException or InvalidOperationException)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable,
                    new { message = "No fue posible validar los permisos para actualizar el 2FA." });
            }
            return Ok(UsuariosBL.Usuario2FaActualizar(request, actor.Trim()));
        }

        [HttpPost("UsuarioGuardarActualizar")]
        [ValidateAntiForgeryToken]
        public ActionResult<ErrorDto> UsuarioGuardarActualizar(UsuarioModel usuarioModel)
        {
            var actor = User.FindFirst("UserName")?.Value ?? User.FindFirst(ClaimTypes.Name)?.Value;
            if (string.IsNullOrWhiteSpace(actor) ||
                !string.Equals(User.FindFirst("app")?.Value, AuthApplications.SSecurity, StringComparison.OrdinalIgnoreCase))
                return Forbid();
            if (usuarioModel.EmpresaId < 0)
                return BadRequest();

            try
            {
                var permissions = new SeguridadPortalBl(_config).sbAdmin_Rols_Load(actor, usuarioModel.EmpresaId);
                if (!permissions.Admin_Portal && !(usuarioModel.EmpresaId > 0 && permissions.Rol_LocalUsers))
                    return Forbid();

                usuarioModel.UsuarioRegistro = actor.Trim();
                usuarioModel.Maquina = HttpContext.GetClientIpForAudit();
                return Ok(UsuariosBL.UsuarioGuardarActualizar(usuarioModel,
                    permissions.Admin_Portal || permissions.Rol_AdminView,
                    permissions.Admin_Portal || permissions.Rol_DirGlobal,
                    permissions.Admin_Portal));
            }
            catch (Exception ex)
            {
                return Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                    title: "No fue posible validar los permisos para guardar el usuario.", detail: ex.GetBaseException().Message);
            }
        }

        
        [HttpGet("UsuarioClientesConsultar")]
        public ErrorDto<List<UsuarioClienteDto>> UsuarioClientesConsultar(string nombreUsuario)
        {
            return UsuariosBL.UsuarioClientesConsultar(nombreUsuario);
        }


        [HttpPost("UsuarioClienteAsignar")]
        [ValidateAntiForgeryToken]
        public ErrorDto UsuarioClienteAsignar(UsuarioClienteAsignaDto usuarioClienteAsignaDto)
        {
            usuarioClienteAsignaDto.Maquina = HttpContext.GetClientIpForAudit();
            return UsuariosBL.UsuarioClienteAsignar(usuarioClienteAsignaDto);
        }


        [HttpGet("UsuarioCuentaTiposTransaccionObtener")]
        public ErrorDto<List<TipoTransaccionBitacora>> UsuarioCuentaTiposTransaccionObtener()
        {
            return UsuariosBL.UsuarioCuentaTiposTransaccionObtener();
        }


        [HttpPost("UsuarioBitacoraConsultar")]
        [ValidateAntiForgeryToken]
        public ErrorDto<List<UsuarioCuentaBitacora>> UsuarioBitacoraConsultar(UsuarioBitacoraRequest usuarioCuentaBitacoraRequestDto)
        {
            return UsuariosBL.UsuarioBitacoraConsultar(usuarioCuentaBitacoraRequestDto);
        }


        [HttpGet("UsuarioClienteRolesConsultar")]
        public ErrorDto<List<UsuarioClienteRolDto>> UsuarioClienteRolesConsultar(string nombreUsuario, int codEmpresa)
        {
            return UsuariosBL.UsuarioClienteRolesConsultar(nombreUsuario, codEmpresa.ToString());
        }

        [HttpGet("UsuarioClienteRolesExplorerObtener")]
        public ErrorDto<List<UsuarioClienteRolDto>> UsuarioClienteRolesExplorerObtener(string nombreUsuario, int codEmpresa)
        {
            return UsuariosBL.UsuarioClienteRolesExplorerObtener(nombreUsuario, codEmpresa);
        }

        [HttpGet("RolMiembrosExplorerObtener")]
        public ErrorDto<List<RolMiembroExplorerDto>> RolMiembrosExplorerObtener(string rolId, int codEmpresa)
        {
            return UsuariosBL.RolMiembrosExplorerObtener(rolId, codEmpresa);
        }


        [HttpPost("UsuarioClienteRolAsignar")]
        [ValidateAntiForgeryToken]
        public ErrorDto UsuarioClienteRolAsignar(UsuarioClienteRolAsignaDto usuarioClienteRolAsignaDto)
        {
            return UsuariosBL.UsuarioClienteRolAsignar(usuarioClienteRolAsignaDto);
        }

    }
}
