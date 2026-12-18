using Dapper;
using Galileo.Models.AF;
using Galileo.Models.ERROR;
using System.Data;
using System.Globalization;

namespace Galileo.DataBaseTier.ProGrX_Beneficios
{
    public partial class FrmAfBeneFormulariosDB
    {
        private static readonly string[] FormatosFechaFiltro = { "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd" };

        /// <summary>
        /// Obtiene el reporte pivote de respuestas de un formulario mediante SP.
        /// </summary>
        /// <param name="datos">Datos del reporte (formulario, rango de fechas).</param>
        /// <returns>Resultado del reporte.</returns>
        public ErrorDto<object> AfBeneficiosReporte_Obtener(FrmReporteDatos datos)
        {
            var result = DbHelper.WithConn(CreatePortalDb(), datos.codCliente, connection =>
                (object)connection.Query("spBene_W_FormRespuestasPivot", new
                {
                    ID_FORM = datos.id_frm,
                    FechaInicio = LeerFechaFiltro(datos.fechaInicio),
                    // El SP filtra REGISTRO_FECHA (datetime) <= @FechaFin (date, 00:00):
                    // se envía el día siguiente para incluir completo el último día.
                    FechaFin = LeerFechaFiltro(datos.fechaFin)?.AddDays(1)
                }, commandType: CommandType.StoredProcedure).ToList());

            return result;
        }

        /// <summary>
        /// Convierte una fecha de filtro en formato ISO a fecha sin hora; vacío equivale a sin filtro.
        /// </summary>
        private static DateTime? LeerFechaFiltro(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor))
            {
                return null;
            }

            return DateTime.ParseExact(
                valor,
                FormatosFechaFiltro,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None).Date;
        }

        /// <summary>
        /// Obtiene el reporte de respuestas de un formulario por socio, completando datos faltantes.
        /// </summary>
        /// <param name="datos">Datos del reporte (formulario, cédula).</param>
        /// <returns>Lista de datos del reporte.</returns>
        public ErrorDto<List<ReporteFormularioDatos>> AfBeneficiosReporteSocio_Obtener(FrmReporteDatos datos)
        {
            return DbHelper.WithConn(CreatePortalDb(), datos.codCliente, connection =>
            {
                var lista = connection.Query<ReporteFormularioDatos>(
                    "EXEC spAFI_Bene_FormularioRepSocio @id_frm, @cedula",
                    new { datos.id_frm, cedula = datos.cedula?.Trim() }).ToList();

                CompletarDatosReporte(lista);
                return lista;
            });
        }

        /// <summary>
        /// Completa el beneficio, cédula y fecha en las filas que los tengan nulos (toma la primera fila válida).
        /// </summary>
        private static void CompletarDatosReporte(List<ReporteFormularioDatos> lista)
        {
            var primera = lista.FirstOrDefault();
            if (primera == null)
            {
                return;
            }

            foreach (var item in lista.Where(x => x.cod_beneficio == null))
            {
                item.cod_beneficio = primera.cod_beneficio;
                item.cedula = primera.cedula;
                item.registro_fecha = primera.registro_fecha;
            }
        }
    }
}
