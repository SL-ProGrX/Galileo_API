using System.Data;
using Dapper;

namespace Galileo_API.DataBaseTier.ProGrX_Polizas
{
    // Nombres de pila del asociado: los SP de cierre los devuelven truncados.
    public partial class FrmCrPolizaProcEnvioDb
    {
        private const string CampoCedula = "CEDULA";

        /// <summary>
        /// Reparte SOCIOS.NOMBREv2 en Nombre 1 y Nombre 2. Si el asociado no lo tiene,
        /// muestra el nombre completo que devuelve el SP.
        /// Se consulta por lotes para no superar el límite de parámetros de SQL Server.
        /// </summary>
        private static void CompletarNombreSocio(IDbConnection conn, List<Dictionary<string, object?>> rows)
        {
            var cedulas = rows
                .Select(row => LeerTexto(row, CampoCedula))
                .Where(cedula => cedula.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var nombres = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var lote in cedulas.Chunk(500))
            {
                const string sql = @"
                    SELECT CEDULA AS Cedula, NOMBREv2 AS Nombre
                    FROM SOCIOS
                    WHERE CEDULA IN @Cedulas";

                foreach (var socio in conn.Query<NombreSocioRow>(
                    sql, new { Cedulas = lote }, commandTimeout: CommandTimeoutSeconds))
                {
                    nombres[socio.Cedula.Trim()] = socio.Nombre?.Trim() ?? string.Empty;
                }
            }

            foreach (var row in rows)
                AsignarNombres(row, nombres);
        }

        private static void AsignarNombres(Dictionary<string, object?> row, Dictionary<string, string> nombres)
        {
            if (nombres.TryGetValue(LeerTexto(row, CampoCedula), out var nombre) && nombre.Length > 0)
            {
                var partes = nombre.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                row["NOMBRE_1"] = partes[0];
                row["NOMBRE_2"] = partes.Length > 1 ? partes[1] : string.Empty;
                return;
            }

            row["NOMBRE_1"] = LeerTexto(row, "NOMBRE_COMPLETO");
            row["NOMBRE_2"] = string.Empty;
        }

        private sealed class NombreSocioRow
        {
            public string Cedula { get; set; } = string.Empty;
            public string? Nombre { get; set; }
        }

        private static string LeerTexto(Dictionary<string, object?> row, string campo)
            => row.TryGetValue(campo, out var valor)
                ? Convert.ToString(valor)?.Trim() ?? string.Empty
                : string.Empty;
    }
}
