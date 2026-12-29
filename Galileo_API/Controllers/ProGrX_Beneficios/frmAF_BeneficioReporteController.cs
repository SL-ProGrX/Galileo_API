using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Galileo.Models.AF;
using Galileo.Models.ERROR;
using Galileo_API.BusinessLogic.ProGrX_Beneficios;

namespace Galileo_API.Controllers.ProGrX_Beneficios
{
    /// <summary>
    /// Endpoints de Reportes de Beneficios (frmAF_BeneficioReporte).
    /// </summary>
    [Route("api/frmAF_BeneficioReporte")]
    [ApiController]
    public class FrmAfBeneficioReporteController : ControllerBase
    {
        private readonly FrmAfBeneficioReporteBL _bl;

        public FrmAfBeneficioReporteController(IConfiguration config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            _bl = new FrmAfBeneficioReporteBL(config);
        }

        /// <summary>Lista de beneficios para reportes.</summary>
        [Authorize]
        [HttpGet("BeneficioLista_Obtener")]
        public ErrorDto<List<AfiBeneficiosData>> BeneficioLista_Obtener(int CodCliente)
            => _bl.BeneficioLista_Obtener(CodCliente);

        /// <summary>Beneficios de desastre para el filtro del informe.</summary>
        [Authorize]
        [HttpGet("DesastreBeneficioLista_Obtener")]
        public ErrorDto<List<AfiBeneDesastreBeneficioData>> DesastreBeneficioLista_Obtener(int CodCliente)
            => _bl.DesastreBeneficioLista_Obtener(CodCliente);

        /// <summary>Catálogo de estados de beneficios.</summary>
        [Authorize]
        [HttpGet("EstadoLista_Obtener")]
        public ErrorDto<List<AfiBeneficiosData>> EstadoLista_Obtener(int CodCliente)
            => _bl.EstadoLista_Obtener(CodCliente);

        /// <summary>Formularios dinámicos vigentes.</summary>
        [Authorize]
        [HttpGet("FormularioLista_Obtener")]
        public ErrorDto<List<AfiBeneFormularioItemData>> FormularioLista_Obtener(int CodCliente)
            => _bl.FormularioLista_Obtener(CodCliente);

        /// <summary>Cubo de desembolsos para exportar, filtrado por beneficio y cédula del titular.</summary>
        [Authorize]
        [HttpPost("CuboReporte_Obtener")]
        public ErrorDto<List<CuboBeneficiosData>> CuboReporte_Obtener([FromBody] AfiBeneCuboFiltros filtros)
            => _bl.CuboReporte_Obtener(filtros);

        /// <summary>Informe de beneficios por desastre, una fila por expediente.</summary>
        [Authorize]
        [HttpPost("DesastreReporte_Obtener")]
        public ErrorDto<List<AfiBeneDesastreReporteData>> DesastreReporte_Obtener([FromBody] AfiBeneDesastreFiltros filtros)
            => _bl.DesastreReporte_Obtener(filtros);
    }
}
