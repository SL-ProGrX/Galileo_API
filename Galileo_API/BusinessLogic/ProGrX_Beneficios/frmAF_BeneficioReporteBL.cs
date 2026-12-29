using Galileo.DataBaseTier.ProGrX_Beneficios;
using Galileo.Models.AF;
using Galileo.Models.ERROR;

namespace Galileo_API.BusinessLogic.ProGrX_Beneficios
{
    /// <summary>
    /// Lógica de negocio de Reportes de Beneficios (frmAF_BeneficioReporte).
    /// </summary>
    public class FrmAfBeneficioReporteBL
    {
        private readonly FrmAfBeneficioReporteDB _db;

        public FrmAfBeneficioReporteBL(IConfiguration config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            _db = new FrmAfBeneficioReporteDB(config);
        }

        /// <summary>Lista de beneficios para reportes.</summary>
        public ErrorDto<List<AfiBeneficiosData>> BeneficioLista_Obtener(int CodCliente)
            => _db.BeneficioLista_Obtener(CodCliente);

        /// <summary>Beneficios de desastre para el filtro del informe.</summary>
        public ErrorDto<List<AfiBeneDesastreBeneficioData>> DesastreBeneficioLista_Obtener(int CodCliente)
            => _db.DesastreBeneficioLista_Obtener(CodCliente);

        /// <summary>Catálogo de estados de beneficios.</summary>
        public ErrorDto<List<AfiBeneficiosData>> EstadoLista_Obtener(int CodCliente)
            => _db.EstadoLista_Obtener(CodCliente);

        /// <summary>Formularios dinámicos vigentes.</summary>
        public ErrorDto<List<AfiBeneFormularioItemData>> FormularioLista_Obtener(int CodCliente)
            => _db.FormularioLista_Obtener(CodCliente);

        /// <summary>Cubo de desembolsos filtrado por beneficio y cédula del titular.</summary>
        public ErrorDto<List<CuboBeneficiosData>> CuboReporte_Obtener(AfiBeneCuboFiltros filtros)
            => _db.CuboReporte_Obtener(filtros);

        /// <summary>Informe de beneficios por desastre.</summary>
        public ErrorDto<List<AfiBeneDesastreReporteData>> DesastreReporte_Obtener(AfiBeneDesastreFiltros filtros)
            => _db.DesastreReporte_Obtener(filtros);
    }
}
