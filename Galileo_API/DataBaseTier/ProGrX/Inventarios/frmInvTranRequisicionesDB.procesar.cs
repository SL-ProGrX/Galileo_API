using Dapper;
using Galileo.Models.ERROR;
using Galileo.Models.INV;
using System.Data;

namespace Galileo.DataBaseTier
{
    public partial class FrmInvTranRequisicionesDB
    {
        private const string EstadoPendiente = "N";

        /// <summary>
        /// Registra las cantidades a despachar de una requisición procesada con pendientes.
        /// </summary>
        /// <param name="CodEmpresa">Código de empresa.</param>
        /// <param name="CodRequisicion">Código de requisición.</param>
        /// <param name="lineas">Cantidad que se entrega ahora por línea.</param>
        /// <param name="usuario">Usuario autenticado.</param>
        /// <returns>Resultado del guardado.</returns>
        public ErrorDto InvTranRequisicion_Despacho_Guardar(
            int CodEmpresa,
            int CodRequisicion,
            List<InvReqDespachoLinea>? lineas,
            string usuario)
        {
            if (lineas is null || lineas.Count == 0)
            {
                return DbHelper.ErrorResponse("Las cantidades a despachar son requeridas.", -2);
            }

            return InvTranRequisiciones_Proceso_Ejecutar(
                CodEmpresa,
                CodRequisicion,
                usuario,
                [EstadoPendiente],
                (connection, transaction) =>
                {
                    foreach (InvReqDespachoLinea item in lineas)
                    {
                        // solicitado es el acumulado que el procedimiento pasa a despacho.
                        int afectadas = connection.Execute(
                            """
                            UPDATE pv_requi_detalle
                            SET solicitado = ISNULL(despacho, 0) + @Despachar
                            WHERE cod_requisicion = @CodRequisicion
                              AND linea = @Linea
                              AND @Despachar >= 0
                              AND ISNULL(despacho, 0) + @Despachar <= cantidad
                            """,
                            new { CodRequisicion, Linea = item.linea, Despachar = item.despachar },
                            transaction);

                        if (afectadas == 0)
                        {
                            return DbHelper.ErrorResponse(
                                $"No puede despachar esta cantidad en la línea {item.linea}.", -2);
                        }
                    }

                    return DbHelper.OkResponse("Cantidades despachadas guardadas correctamente.");
                });
        }

        /// <summary>
        /// Procesa una requisición autorizada o con despacho pendiente.
        /// </summary>
        /// <param name="CodEmpresa">Código de empresa.</param>
        /// <param name="CodRequisicion">Código de requisición.</param>
        /// <param name="usuario">Usuario autenticado.</param>
        /// <returns>Resultado del proceso.</returns>
        public ErrorDto InvTranRequisicion_Procesar(
            int CodEmpresa,
            int CodRequisicion,
            string usuario)
        {
            return InvTranRequisiciones_Proceso_Ejecutar(
                CodEmpresa,
                CodRequisicion,
                usuario,
                [EstadoAutorizada, EstadoPendiente],
                (connection, transaction) =>
                {
                    // El procedimiento no admite solicitado nulo.
                    connection.Execute(
                        """
                        UPDATE pv_requi_detalle
                        SET solicitado = ISNULL(despacho, 0)
                        WHERE cod_requisicion = @CodRequisicion
                          AND solicitado IS NULL
                        """,
                        new { CodRequisicion },
                        transaction);

                    bool hayPendientes = connection.ExecuteScalar<int>(
                        """
                        SELECT COUNT(1)
                        FROM pv_requi_detalle
                        WHERE cod_requisicion = @CodRequisicion
                          AND solicitado < ISNULL(cantidad, 0)
                        """,
                        new { CodRequisicion },
                        transaction) > 0;

                    connection.Execute(
                        "spINV_W_Requisicion_Procesa",
                        new
                        {
                            Requisicion = CodRequisicion,
                            Procesa_Usuario = usuario.Trim(),
                            Estado = hayPendientes ? EstadoPendiente : "P"
                        },
                        transaction,
                        commandType: CommandType.StoredProcedure);

                    return DbHelper.OkResponse(
                        hayPendientes
                            ? "Requisición procesada con cantidades pendientes."
                            : "Requisición procesada correctamente.");
                });
        }

        /// <summary>
        /// Valida estado y Rol Encargado y ejecuta el cambio en la misma transacción.
        /// </summary>
        private ErrorDto InvTranRequisiciones_Proceso_Ejecutar(
            int codEmpresa,
            int codRequisicion,
            string usuario,
            string[] estadosPermitidos,
            Func<IDbConnection, IDbTransaction, ErrorDto> procesar)
        {
            if (codRequisicion <= 0 || string.IsNullOrWhiteSpace(usuario))
            {
                return DbHelper.ErrorResponse("La requisición y el usuario son requeridos.", -2);
            }

            var resultado = DbHelper.WithConn(
                InvTranRequisiciones_Portal_Crear(),
                codEmpresa,
                connection =>
                {
                    connection.Open();
                    using var transaction = connection.BeginTransaction();

                    string? motivo = InvTranRequisiciones_Proceso_Motivo(
                        connection, transaction, codRequisicion, usuario.Trim(), estadosPermitidos);
                    if (motivo is not null)
                    {
                        return DbHelper.ErrorResponse(motivo, -2);
                    }

                    var respuesta = procesar(connection, transaction);
                    if (respuesta.Code == 0)
                    {
                        transaction.Commit();
                    }

                    return respuesta;
                });

            return resultado.Code == 0 && resultado.Result is not null
                ? resultado.Result
                : DbHelper.ErrorResponse(
                    resultado.Description ?? "Error al procesar la requisición.",
                    resultado.Code.GetValueOrDefault(-1));
        }

        /// <summary>
        /// Obtiene el motivo que impide al usuario procesar la requisición.
        /// </summary>
        private static string? InvTranRequisiciones_Proceso_Motivo(
            IDbConnection connection,
            IDbTransaction transaction,
            int codRequisicion,
            string usuario,
            string[] estadosPermitidos)
        {
            var requisicion = connection.QueryFirstOrDefault<InvReqAutorizacionData>(
                """
                SELECT R.estado,
                       RTRIM(ISNULL(R.cod_unidad, '')) AS cod_unidad,
                       RTRIM(ISNULL(R.genera_user, '')) AS genera_user,
                       CAST(ISNULL(E.mancomunado, 0) AS bit) AS mancomunado
                FROM pv_requisiciones R WITH (UPDLOCK, HOLDLOCK)
                LEFT JOIN pv_entrada_salida E
                    ON E.cod_entsal = R.cod_entsal
                WHERE R.cod_requisicion = @CodRequisicion
                """,
                new { CodRequisicion = codRequisicion },
                transaction);

            if (requisicion is null || !estadosPermitidos.Contains(requisicion.estado))
            {
                return "La requisición no existe o su estado no permite esta acción.";
            }

            if (requisicion.mancomunado
                && string.Equals(requisicion.genera_user, usuario, StringComparison.OrdinalIgnoreCase))
            {
                return "No puede procesar esta requisición porque es el usuario solicitante.";
            }

            bool tieneRol = connection.ExecuteScalar<int>(
                """
                SELECT COUNT(1)
                FROM CORE_UENS_USUARIOS_ROLES
                WHERE CORE_USUARIO = @Usuario
                  AND COD_UNIDAD = @CodUnidad
                  AND ROL_ENCARGADO = 1
                """,
                new { Usuario = usuario, CodUnidad = requisicion.cod_unidad },
                transaction) > 0;

            return tieneRol
                ? null
                : "No tiene permiso para procesar esta requisición.";
        }
    }
}
