using Dapper;
using Galileo.Models.ERROR;
using Galileo.Models.INV;
using System.Data;

namespace Galileo.DataBaseTier
{
    public partial class FrmInvTranRequisicionesDB
    {
        private const string EstadoSolicitada = "S";
        private const string EstadoAutorizada = "A";
        private const string EstadoRechazada = "R";

        /// <summary>
        /// Indica si el usuario puede autorizar o rechazar la requisición.
        /// </summary>
        /// <param name="CodEmpresa">Código de empresa.</param>
        /// <param name="CodRequisicion">Código de requisición.</param>
        /// <param name="usuario">Usuario autenticado.</param>
        /// <returns>Código cero cuando puede resolverla; en otro caso el motivo.</returns>
        public ErrorDto InvTranRequisicion_Autorizacion_Validar(
            int CodEmpresa,
            int CodRequisicion,
            string usuario)
        {
            if (CodRequisicion <= 0 || string.IsNullOrWhiteSpace(usuario))
            {
                return DbHelper.ErrorResponse(
                    "La requisición y el usuario son requeridos.",
                    -2);
            }

            var result = DbHelper.WithConn(
                InvTranRequisiciones_Portal_Crear(),
                CodEmpresa,
                connection => InvTranRequisiciones_Autorizacion_Motivo(
                    connection,
                    null,
                    CodRequisicion,
                    usuario.Trim()));

            return InvTranRequisiciones_Autorizacion_Responder(
                result,
                "El usuario puede resolver la requisición.");
        }

        /// <summary>
        /// Autoriza o rechaza una requisición solicitada.
        /// </summary>
        /// <param name="CodEmpresa">Código de empresa.</param>
        /// <param name="CodRequisicion">Código de requisición.</param>
        /// <param name="resolucion">A para autorizar o R para rechazar.</param>
        /// <param name="usuario">Usuario autenticado.</param>
        /// <returns>Resultado de la resolución.</returns>
        public ErrorDto InvTranRequisicion_Resolver(
            int CodEmpresa,
            int CodRequisicion,
            string? resolucion,
            string usuario)
        {
            string estado = resolucion?.Trim().ToUpperInvariant() ?? string.Empty;

            if (CodRequisicion <= 0 || string.IsNullOrWhiteSpace(usuario))
            {
                return DbHelper.ErrorResponse(
                    "La requisición y el usuario son requeridos.",
                    -2);
            }

            if (estado != EstadoAutorizada && estado != EstadoRechazada)
            {
                return DbHelper.ErrorResponse(
                    "La resolución debe ser autorizar o rechazar.",
                    -2);
            }

            var result = DbHelper.WithConn(
                InvTranRequisiciones_Portal_Crear(),
                CodEmpresa,
                connection =>
                {
                    connection.Open();
                    using var transaction = connection.BeginTransaction();

                    string? motivo = InvTranRequisiciones_Autorizacion_Motivo(
                        connection,
                        transaction,
                        CodRequisicion,
                        usuario.Trim());

                    if (motivo is null)
                    {
                        connection.Execute(
                            """
                            UPDATE pv_requisiciones
                            SET estado = @Estado,
                                autoriza_user = @Usuario,
                                autoriza_fecha = GETDATE()
                            WHERE cod_requisicion = @CodRequisicion
                            """,
                            new
                            {
                                Estado = estado,
                                Usuario = usuario.Trim(),
                                CodRequisicion
                            },
                            transaction);

                        transaction.Commit();
                    }

                    return motivo;
                });

            return InvTranRequisiciones_Autorizacion_Responder(
                result,
                estado == EstadoAutorizada
                    ? "Requisición autorizada correctamente."
                    : "Requisición rechazada correctamente.");
        }

        /// <summary>
        /// Convierte el motivo de bloqueo en la respuesta del endpoint.
        /// </summary>
        /// <param name="result">Resultado de la validación.</param>
        /// <param name="mensajeCorrecto">Mensaje cuando no hay bloqueo.</param>
        /// <returns>Respuesta para el cliente.</returns>
        private static ErrorDto InvTranRequisiciones_Autorizacion_Responder(
            ErrorDto<string?> result,
            string mensajeCorrecto)
        {
            if (result.Code != 0)
            {
                return DbHelper.ErrorResponse(
                    result.Description ?? "Error al validar la autorización.",
                    result.Code.GetValueOrDefault(-1));
            }

            return result.Result is null
                ? DbHelper.OkResponse(mensajeCorrecto)
                : DbHelper.ErrorResponse(result.Result, -2);
        }

        /// <summary>
        /// Obtiene el motivo que impide al usuario resolver la requisición.
        /// </summary>
        /// <param name="connection">Conexión de la empresa.</param>
        /// <param name="transaction">Transacción activa; bloquea el registro cuando existe.</param>
        /// <param name="codRequisicion">Código de requisición.</param>
        /// <param name="usuario">Usuario autenticado.</param>
        /// <returns>Motivo del bloqueo o null si puede resolverla.</returns>
        private static string? InvTranRequisiciones_Autorizacion_Motivo(
            IDbConnection connection,
            IDbTransaction? transaction,
            int codRequisicion,
            string usuario)
        {
            var requisicion = connection.QueryFirstOrDefault<InvReqAutorizacionData>(
                """
                SELECT R.estado,
                       RTRIM(ISNULL(R.cod_unidad, '')) AS cod_unidad,
                       RTRIM(ISNULL(R.genera_user, '')) AS genera_user,
                       CAST(ISNULL(E.mancomunado, 0) AS bit) AS mancomunado
                FROM pv_requisiciones R WITH (UPDLOCK)
                LEFT JOIN pv_entrada_salida E
                    ON E.cod_entsal = R.cod_entsal
                WHERE R.cod_requisicion = @CodRequisicion
                """,
                new { CodRequisicion = codRequisicion },
                transaction);

            if (requisicion is null)
            {
                return "No se encontró la requisición.";
            }

            if (requisicion.estado != EstadoSolicitada)
            {
                return "La requisición no está solicitada.";
            }

            if (requisicion.cod_unidad.Length == 0)
            {
                return "La requisición no tiene centro de costo. Edítela y guárdela antes de autorizar.";
            }

            if (requisicion.mancomunado
                && string.Equals(requisicion.genera_user, usuario, StringComparison.OrdinalIgnoreCase))
            {
                return "No puede autorizar esta requisición porque es el usuario solicitante.";
            }

            bool tieneRol = connection.ExecuteScalar<int>(
                """
                SELECT COUNT(1)
                FROM CORE_UENS_USUARIOS_ROLES
                WHERE CORE_USUARIO = @Usuario
                  AND COD_UNIDAD = @CodUnidad
                  AND ROL_AUTORIZA = 1
                """,
                new { Usuario = usuario, CodUnidad = requisicion.cod_unidad },
                transaction) > 0;

            return tieneRol
                ? null
                : "No tiene permiso de rol para realizar esta acción.";
        }
    }
}
