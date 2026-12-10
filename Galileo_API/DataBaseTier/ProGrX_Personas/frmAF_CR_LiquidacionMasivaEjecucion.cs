using Dapper;
using Microsoft.Data.SqlClient;
using Galileo.Models.ProGrX_Personas;
using System.Data;

namespace Galileo.DataBaseTier.ProGrX_Personas
{
    /// <summary>
    /// Ejecuta la liquidación de una renuncia dentro de su propia transacción, de modo que
    /// si falla no quede ningún movimiento aplicado y la renuncia siga pendiente.
    /// La única excepción es la creación del fondo SINPE del reingreso, que no debe
    /// detener la liquidación.
    /// </summary>
    internal static class FrmAFCrLiquidacionMasivaEjecucion
    {
        private const int TiempoMaximoSegundos = 300;
        private const int ErrorConteoTransacciones = 266;
        private const int SeveridadInformativa = 10;

        private const string SqlIniciarTransaccion = "SET IMPLICIT_TRANSACTIONS OFF; BEGIN TRANSACTION;";

        // Varios SP internos hacen ROLLBACK completo y el principal continúa: con
        // transacciones implícitas, lo que ejecute después tampoco se confirma solo.
        private const string SqlActivarImplicitas = "SET IMPLICIT_TRANSACTIONS ON;";

        private const string SqlConfirmar =
            "SET IMPLICIT_TRANSACTIONS OFF; WHILE @@TRANCOUNT > 0 COMMIT TRANSACTION;";

        private const string SqlRevertir =
            "SET IMPLICIT_TRANSACTIONS OFF; IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;";

        private const string SqlLiqRenuncia =
            "SELECT LIQ FROM AFI_CR_RENUNCIAS WHERE COD_RENUNCIA = @Renuncia;";

        private const string AvisoFondoSinpe =
            "La renuncia se liquidó, pero no se pudo crear el fondo SINPE del reingreso. Créelo manualmente.";

        private const string SinMovimientos = "No se aplicó ningún movimiento y la renuncia sigue pendiente.";

        private static readonly string[] ProcedimientosFondoSinpe =
            ["spFND_CrearFondoSINPE", "sp_AfiActualizarSinpeCES"];

        /// <summary>
        /// Liquida la renuncia. Devuelve el consecutivo de la liquidación y, si corresponde,
        /// el aviso de que el fondo SINPE quedó sin crear.
        /// </summary>
        public static (int Liq, string? Aviso) Liquidar(SqlConnection conn, string usuario, AfLiqMasivaDetalleRow row)
        {
            ValidarPendiente(conn, row.Cod_Renuncia);

            try
            {
                return (LiquidarEnTransaccion(conn, usuario, row), null);
            }
            catch (SqlException ex) when (EsFalloFondoSinpe(ex))
            {
                return LiquidarSinFondoSinpe(conn, usuario, row);
            }
        }

        /// <summary>
        /// Traduce el error a un mensaje entendible para el usuario.
        /// </summary>
        public static string MensajeParaUsuario(Exception ex)
        {
            if (ex is not SqlException sql)
                return ex.Message;

            return sql.Number switch
            {
                // Validaciones propias (THROW 50001 a 50003): ya vienen redactadas.
                >= 50001 and <= 50003 => sql.Message,
                -2 => $"La liquidación tardó demasiado y se canceló. {SinMovimientos} Intente de nuevo.",
                1205 or 1222 => $"Otro proceso estaba usando la información de esta persona. {SinMovimientos} Intente de nuevo.",
                _ => $"No fue posible liquidar la renuncia. {SinMovimientos} Detalle para soporte: {sql.Message}"
            };
        }

        private static void ValidarPendiente(SqlConnection conn, int renuncia)
        {
            // El SP no hace nada si LIQ es -1 o ya tiene liquidación; no debe contarse como éxito.
            var liqPrevia = ObtenerLiq(conn, renuncia);
            if (liqPrevia == -1)
                throw new InvalidOperationException(
                    "La renuncia quedó a medias en un intento anterior y requiere revisión manual.");
            if (liqPrevia is > 0)
                throw new InvalidOperationException($"La renuncia ya fue liquidada (liquidación {liqPrevia}).");
        }

        private static int LiquidarEnTransaccion(SqlConnection conn, string usuario, AfLiqMasivaDetalleRow row)
        {
            conn.Execute(SqlIniciarTransaccion);
            var confirmada = false;

            try
            {
                conn.Execute(SqlActivarImplicitas);
                EjecutarProcedimiento(conn, usuario, row);

                var liq = ObtenerLiq(conn, row.Cod_Renuncia);
                if (liq is not > 0)
                    throw new InvalidOperationException($"La liquidación no se completó. {SinMovimientos}");

                conn.Execute(SqlConfirmar);
                confirmada = true;
                return liq.Value;
            }
            finally
            {
                if (!confirmada)
                    conn.Execute(SqlRevertir);
            }
        }

        /// <summary>
        /// Repite la liquidación sin la transacción externa: así el SP del fondo SINPE
        /// revierte solamente lo suyo y el resto de la liquidación queda aplicado.
        /// Solo se usa después de que el intento con transacción falló en ese paso.
        /// </summary>
        private static (int Liq, string? Aviso) LiquidarSinFondoSinpe(
            SqlConnection conn, string usuario, AfLiqMasivaDetalleRow row)
        {
            string? aviso = null;

            try
            {
                EjecutarProcedimiento(conn, usuario, row);
            }
            catch (SqlException ex) when (EsFalloFondoSinpe(ex))
            {
                aviso = AvisoFondoSinpe;
            }
            catch (SqlException ex)
            {
                throw new InvalidOperationException(
                    $"La liquidación pudo quedar a medias y requiere revisión manual. Detalle para soporte: {ex.Message}", ex);
            }

            var liq = ObtenerLiq(conn, row.Cod_Renuncia);
            if (liq is not > 0)
                throw new InvalidOperationException("La liquidación no se completó y requiere revisión manual.");

            return (liq.Value, aviso);
        }

        private static void EjecutarProcedimiento(SqlConnection conn, string usuario, AfLiqMasivaDetalleRow row)
        {
            conn.Execute(FrmAFCrLiquidacionMasivaDB.SqlValidarDestinoJudicial, new { RenunciaId = row.Cod_Renuncia });
            conn.Execute(
                "spAFI_Renuncia_Liquidacion_Procesa",
                new { RenunciaId = row.Cod_Renuncia, Usuario = usuario, row.S06 },
                commandType: CommandType.StoredProcedure,
                commandTimeout: TiempoMaximoSegundos);
        }

        private static int? ObtenerLiq(SqlConnection conn, int renuncia) =>
            conn.QueryFirstOrDefault<int?>(SqlLiqRenuncia, new { Renuncia = renuncia });

        // El primer error real indica dónde se originó la falla.
        private static bool EsFalloFondoSinpe(SqlException ex)
        {
            var origen = ex.Errors.Cast<SqlError>()
                .FirstOrDefault(e => e.Class > SeveridadInformativa && e.Number != ErrorConteoTransacciones);

            return origen?.Procedure is { } procedimiento &&
                   Array.Exists(ProcedimientosFondoSinpe,
                       nombre => procedimiento.EndsWith(nombre, StringComparison.OrdinalIgnoreCase));
        }
    }
}
