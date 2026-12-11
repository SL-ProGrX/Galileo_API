using System.Data;
using Dapper;
using Galileo_API.Models.ProGrX_Polizas;

namespace Galileo_API.DataBaseTier.ProGrX_Polizas
{
    // Retención de la póliza ligada a cada crédito: número de operación, cuota y estado.
    public partial class FrmCrPolizaProcEnvioDb
    {
        private const string CampoNumRetencion = "NUM_RETENCION";
        private const string CampoCuotaRetencion = "CUOTA_RETENCION";
        private const string CampoEstadoRetencion = "ESTADO_RETENCION";
        private const string CampoCreditoOperacion = "CREDITO_OPERACION";

        // Una retención por crédito y póliza. Cuota y estado son los actuales de la operación de retención.
        private const string SqlRetencionesPoliza = @"
            SELECT Op.ID_SOLICITUD         AS Credito,
                   Op.ID_SOLICITUD_POLIZA  AS Retencion,
                   R.CUOTA                 AS Cuota,
                   CASE WHEN R.ESTADO = 'A' THEN 'Activo' ELSE 'Cancelado' END AS Estado
              FROM CRD_OPERACION_POLIZAS Op
                   INNER JOIN REG_CREDITOS R ON R.ID_SOLICITUD = Op.ID_SOLICITUD_POLIZA
             WHERE Op.COD_POLIZA = @Poliza";

        private static void AgregarDatosRetencion(
            IDbConnection conn,
            List<Dictionary<string, object?>> rows,
            string codPoliza)
        {
            var retenciones = new Dictionary<long, RetencionRow>();

            foreach (var retencion in conn.Query<RetencionRow>(
                SqlRetencionesPoliza, new { Poliza = codPoliza }, commandTimeout: CommandTimeoutSeconds))
            {
                retenciones[retencion.Credito] = retencion;
            }

            foreach (var row in rows)
            {
                // Con análisis Crédito en vida el SP no trae la operación del crédito (viene en 0).
                if (!row.TryGetValue(CampoCreditoOperacion, out var operacion)
                    || !long.TryParse(Convert.ToString(operacion), out var credito)
                    || !retenciones.TryGetValue(credito, out var retencion))
                    continue;

                row[CampoNumRetencion] = retencion.Retencion;
                row[CampoCuotaRetencion] = retencion.Cuota;
                row[CampoEstadoRetencion] = retencion.Estado;
            }
        }

        private static GridColumnDto ColumnaRetencionPoliza()
            => new() { field = CampoNumRetencion, title = GridConstants.Titles.NumRetencionPoliza, width = 2000, align = GridConstants.Align.Center };

        private static IEnumerable<GridColumnDto> ColumnasRetencion()
            => new GridColumnDto[]
            {
                new() { field = CampoCuotaRetencion, title = GridConstants.Titles.CuotaRetencion, width = 1800, align = GridConstants.Align.Right, format = GridConstants.Formats.Numeric2 },
                new() { field = CampoEstadoRetencion, title = GridConstants.Titles.EstadoRetencion, width = 1800, align = GridConstants.Align.Center },
            };

        private sealed class RetencionRow
        {
            public long Credito { get; set; }
            public long Retencion { get; set; }
            public decimal? Cuota { get; set; }
            public string Estado { get; set; } = string.Empty;
        }
    }
}
