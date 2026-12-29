using Dapper;
using Galileo.Models.AF;
using Galileo.Models.ERROR;
using Microsoft.Data.SqlClient;

namespace Galileo.DataBaseTier.ProGrX_Beneficios
{
    public partial class FrmAfBeneficioReporteDB
    {
        // Rango usado cuando no se filtra por fechas; el SP las exige (límites válidos para smalldatetime).
        private const string CuboFechaMinima = "1900-01-01";
        private const string CuboFechaMaxima = "2078-12-31";

        /// <summary>
        /// Obtiene el cubo de desembolsos (remesas pendientes y trasladadas) filtrado por beneficio
        /// y cédula del titular del expediente.
        /// </summary>
        /// <param name="filtros">Filtros del informe.</param>
        /// <returns>Filas del cubo.</returns>
        public ErrorDto<List<CuboBeneficiosData>> CuboReporte_Obtener(AfiBeneCuboFiltros filtros)
        {
            var result = DbHelper.WithConn(CreatePortalDb(), filtros.codCliente, connection =>
            {
                var filas = ConsultarCubo(connection, filtros, "P");

                // Morosidad, adelantos y cancelaciones salen con ambos estados: del segundo solo se toman remesas.
                filas.AddRange(ConsultarCubo(connection, filtros, "T")
                    .Where(f => f.tipo is "Monetario" or "Producto"));

                return FiltrarPorExpediente(connection, filtros, filas);
            });

            if (result.Code != 0)
            {
                return DbHelper.CreateErrorResponse<List<CuboBeneficiosData>>("CuboReporte_Obtener - " + result.Description);
            }

            return result;
        }

        private static List<CuboBeneficiosData> ConsultarCubo(SqlConnection connection, AfiBeneCuboFiltros filtros, string estado)
            => connection.Query<CuboBeneficiosData>(
                "EXEC spAFI_Bene_Cubo_Consulta @fechaInicio, @fechaCorte, @estado",
                new
                {
                    fechaInicio = string.IsNullOrWhiteSpace(filtros.fechaInicio) ? CuboFechaMinima : filtros.fechaInicio,
                    fechaCorte = string.IsNullOrWhiteSpace(filtros.fechaFin) ? CuboFechaMaxima : filtros.fechaFin,
                    estado
                }).ToList();

        /// <summary>
        /// El SP no filtra por beneficio ni por titular (en remesas la cédula es la de quien cobra).
        /// </summary>
        private static List<CuboBeneficiosData> FiltrarPorExpediente(
            SqlConnection connection, AfiBeneCuboFiltros filtros, List<CuboBeneficiosData> filas)
        {
            var cedula = filtros.cedula?.Trim() ?? string.Empty;
            var beneficio = filtros.cod_beneficio?.Trim() ?? string.Empty;

            if (cedula.Length == 0 && beneficio.Length == 0)
            {
                return filas;
            }

            const string sql = @"SELECT CONCAT(RIGHT(CONCAT('00000', ID_BENEFICIO), 5),
                                               TRIM(COD_BENEFICIO),
                                               RIGHT(CONCAT('00000', CONSEC), 5))
                                 FROM vBeneficios_W_Integral
                                 WHERE (@cedula = '' OR CEDULA = @cedula)
                                   AND (@beneficio = '' OR COD_BENEFICIO = @beneficio)";

            var expedientes = connection.Query<string>(sql, new { cedula, beneficio })
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            return filas.Where(f => expedientes.Contains(f.expediente)).ToList();
        }
    }
}
