using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX_Personas;
using Galileo_API.BusinessLogic.ProGrX_Personas;
using Galileo_API.Filters;
using Galileo_API.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Galileo_API.Controllers.ProGrX_Personas
{
    [Authorize]
    [RequiereAccesoFormulario("frmAF_Sectores")]
    [ApiController]
    [Route("api/[controller]")]
    public class FrmAfSectoresController : ControllerBase
    {
        private readonly FrmAfSectoresBL _bl;

        public FrmAfSectoresController(IConfiguration config)
        {
            _bl = new FrmAfSectoresBL(config);
        }        

        [HttpGet("AF_Sectores_Obtener")]
        public ActionResult<ErrorDto<SectoresLista>> AF_Sectores_Obtener([FromQuery] int codEmpresa)
        {
            if (!IntentarObtenerEmpresaValidada(codEmpresa, out var empresa))
                return Forbid();

            return _bl.AF_Sectores_Obtener(empresa);
        }

        [ValidateAntiForgeryToken]
        [HttpPost("AF_Sectores_Guardar")]
        public ActionResult<ErrorDto> AF_Sectores_Guardar([FromQuery] int codEmpresa, [FromQuery] string usuario, [FromBody] SectoresData sector)
        {
            if (!IntentarObtenerEmpresaValidada(codEmpresa, out var empresa))
                return Forbid();

            return _bl.AF_Sectores_Guardar(empresa, User.ObtenerUsuario(), sector);
        }

        [ValidateAntiForgeryToken]
        [HttpDelete("AF_Sectores_Eliminar")]
        public ActionResult<ErrorDto> AF_Sectores_Eliminar([FromQuery] int codEmpresa, [FromQuery] string usuario, [FromQuery] int codSector)
        {
            if (!IntentarObtenerEmpresaValidada(codEmpresa, out var empresa))
                return Forbid();

            return _bl.AF_Sectores_Eliminar(empresa, User.ObtenerUsuario(), codSector);
        }

        private bool IntentarObtenerEmpresaValidada(int codEmpresa, out int empresaValidada)
        {
            empresaValidada = HttpContext.Items["CodEmpresa"] is int empresa ? empresa : 0;
            return empresaValidada > 0 && empresaValidada == codEmpresa;
        }
    }
}
