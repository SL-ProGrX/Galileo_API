using System.Data;
using Dapper;
using Galileo_API.Models.ProGrX_Polizas;

namespace Galileo_API.DataBaseTier.ProGrX_Polizas
{
    // Bloque de póliza externa (datos solo para la garantía prendaria; los SP de cierre no lo devuelven).
    public partial class FrmCrPolizaProcEnvioDb
    {
        private const string PrefijoPolizaExterna = "EXT_";

        private const string SqlPolizasExternasActivas = @"
            SELECT ID_SOLICITUD,
                   LTRIM(RTRIM(CONCAT(A_APELLIDO_1, ' ', A_APELLIDO_2, ' ', A_NOMBRE))) AS EXT_NOMBRE,
                   A_CEDULA          AS EXT_CEDULA,
                   A_NACIMIENTO      AS EXT_FECHA_NACIMIENTO,
                   A_SEXO            AS EXT_SEXO,
                   A_EMAIL           AS EXT_CORREO,
                   A_TEL_MOVIL       AS EXT_TELEFONO,
                   A_PARENTESCO_DESC AS EXT_PARENTESCO,
                   PE_NUMERO         AS EXT_NUMERO_POLIZA,
                   PE_PRIMA          AS EXT_PRIMA,
                   ASEGURADORA_DESC  AS EXT_ASEGURADORA,
                   PE_INICIO         AS EXT_FECHA_INICIO,
                   PE_VENCE          AS EXT_FECHA_VENCIMIENTO,
                   PE_COBERTURA      AS EXT_DETALLE_COBERTURA,
                   PE_NOTAS          AS EXT_OBSERVACIONES
              FROM vCrd_Prendas_Polizas_Externas_Integral
             WHERE PE_ACTIVA = 1 AND ID_SOLICITUD IS NOT NULL
             ORDER BY PE_ID";

        private static bool EsPrendaria(string tipo) => tipo is "PREN" or "PVEH";

        private static void AgregarPolizaExterna(IDbConnection conn, List<Dictionary<string, object?>> rows)
        {
            var polizas = new Dictionary<string, IDictionary<string, object>>();
            var filasPolizas = conn.Query(SqlPolizasExternasActivas, commandTimeout: CommandTimeoutSeconds)
                .Cast<IDictionary<string, object>>();

            foreach (var poliza in filasPolizas)
            {
                // Si una operación tiene varias pólizas activas, prevalece la registrada de última.
                polizas[Convert.ToString(poliza["ID_SOLICITUD"]) ?? string.Empty] = poliza;
            }

            foreach (var row in rows)
            {
                if (!row.TryGetValue("CREDITO_OPERACION", out var operacion)
                    || !polizas.TryGetValue(Convert.ToString(operacion) ?? string.Empty, out var poliza))
                    continue;

                foreach (var campo in poliza.Where(c => c.Key.StartsWith(PrefijoPolizaExterna, StringComparison.Ordinal)))
                    row[campo.Key] = campo.Value;
            }
        }

        // Columnas solicitadas por el cliente para las que no hay origen de datos: se exportan vacías.
        private static GridColumnDto ColumnaSinOrigen(string campo, string titulo)
            => new() { field = "VACIO_" + campo, title = titulo, width = 2000 };

        // Con análisis Crédito los SP no devuelven la operación de retención (ID_SOLICITUD es 0 o la del crédito).
        private static GridColumnDto ColumnaRetencionPoliza(string campo, bool esCredito)
            => esCredito
                ? ColumnaSinOrigen("RETENCION_POLIZA", GridConstants.Titles.NumRetencionPoliza)
                : new() { field = campo, title = GridConstants.Titles.NumRetencionPoliza, width = 2000, align = GridConstants.Align.Center };

        private static GridColumnDto ColumnaDuenoRegistral()
            => ColumnaSinOrigen("DUENO_REGISTRAL", "DUEÑO REGISTRAL (AVALÚO)");

        private static IEnumerable<GridColumnDto> ColumnasRetencionSinOrigen()
            => new[]
            {
                ColumnaSinOrigen("CUOTA_RETENCION", GridConstants.Titles.CuotaRetencion),
                ColumnaSinOrigen("ESTADO_RETENCION", GridConstants.Titles.EstadoRetencion),
            };

        // En hipotecaria y vida no hay origen para la póliza externa: sus columnas quedan vacías.
        private static IEnumerable<GridColumnDto> ColumnasPolizaExterna()
        {
            static GridColumnDto Col(string field, string title, string? format = null)
                => new() { field = PrefijoPolizaExterna + field, title = title, width = 2000, format = format };

            return new[]
            {
                Col("NOMBRE", "NOMBRE"),
                Col("CEDULA", "CEDULA"),
                Col("FECHA_NACIMIENTO", "FECHA NACIMIENTO", GridConstants.Formats.DateYMD),
                Col("SEXO", "SEXO"),
                Col("CORREO", "CORREO"),
                Col("TELEFONO", "TELEFONO"),
                Col("PARENTESCO", "PARENTESCO"),
                Col("NUMERO_POLIZA", "# DE POLIZA"),
                Col("PRIMA", "PRIMA", GridConstants.Formats.Numeric2),
                Col("ASEGURADORA", "ASEGURADORA"),
                Col("FECHA_INICIO", "FECHA DE INICIO", GridConstants.Formats.DateYMD),
                Col("FECHA_VENCIMIENTO", GridConstants.Titles.FechaVencimiento, GridConstants.Formats.DateYMD),
                Col("DETALLE_COBERTURA", "DETALLE COBERTURA"),
                Col("OBSERVACIONES", "OBSERVACIONES"),
            };
        }
    }
}
