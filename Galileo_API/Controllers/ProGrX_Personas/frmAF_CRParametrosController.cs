using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Galileo.Models.ERROR;
using Galileo.Models.ProGrX_Personas;
using Galileo.BusinessLogic.ProGrX_Personas;
using Galileo_API.Extensions;
using Galileo_API.Filters;

namespace Galileo.Controllers.ProGrX_Personas
{
    [Route("api/[controller]")]
    [ApiController]
    [RequiereAccesoFormulario("frmAF_CRParametros")]
    public class FrmAFCrParametrosController : ControllerBase
    {
        private readonly FrmAFCrParametrosBL _bl;
        private readonly IAccesoOpcion _accesoOpcion;
        private const int ModuloClientes = 1;
        private const string Formulario = "frmAF_CRParametros";
        private const string OpcionGuardar = "cmdGuardar";

        public FrmAFCrParametrosController(IConfiguration config, IAccesoOpcion accesoOpcion)
        {
            _bl = new FrmAFCrParametrosBL(config);
            _accesoOpcion = accesoOpcion;
        }

        [Authorize]
        [HttpGet("AF_CRParametros_Obtener")]
        public ActionResult<ErrorDto<List<AfCrParametrosData>>> AF_CRParametros_Obtener(int CodEmpresa)
        {
            if (!IntentarObtenerEmpresaValidada(CodEmpresa, out var empresa))
                return Forbid();

            return _bl.AF_CRParametros_Obtener(empresa);
        }

        [Authorize]
        [HttpGet("AF_CRParametros_Permiso_Guardar")]
        public ActionResult<ErrorDto<bool>> AF_CRParametros_Permiso_Guardar(int CodEmpresa)
        {
            if (!IntentarObtenerEmpresaValidada(CodEmpresa, out var empresa))
                return Forbid();

            return new ErrorDto<bool>
            {
                Code = 0,
                Description = "Ok",
                Result = PuedeGuardar(empresa)
            };
        }

        [Authorize]
        [ValidateAntiForgeryToken]
        [HttpPost("AF_CRParametros_Guardar")]
        public ActionResult<ErrorDto> AF_CRParametros_Guardar(int CodEmpresa, string usuario, [FromBody] AfCrParametrosData parametros)
        {
            if (!IntentarObtenerEmpresaValidada(CodEmpresa, out var empresa) || !PuedeGuardar(empresa))
                return Forbid();

            return _bl.AF_CRParametros_Guardar(empresa, User.ObtenerUsuario(), parametros);
        }

        private bool IntentarObtenerEmpresaValidada(int codEmpresa, out int empresaValidada)
        {
            empresaValidada = HttpContext.Items["CodEmpresa"] is int empresa ? empresa : 0;
            return empresaValidada > 0 && empresaValidada == codEmpresa;
        }

        private bool PuedeGuardar(int empresa)
        {
            return _accesoOpcion.TieneAcceso(empresa, User.ObtenerUsuario(), ModuloClientes, Formulario, OpcionGuardar);
        }
    }
}
