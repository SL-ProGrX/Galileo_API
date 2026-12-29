using Dapper;
using Galileo.Models.ERROR;
using Galileo.Models.INV;
using System.Data;
using System.Globalization;

namespace Galileo.DataBaseTier
{
    public partial class FrmInvTranRequisicionesDB
    {
        /// <summary>
        /// Inserta el encabezado de una requisición con las columnas usadas por VB6.
        /// </summary>
        /// <param name="CodEmpresa">Código de empresa.</param>
        /// <param name="request">Datos de la requisición.</param>
        /// <returns>Consecutivo generado.</returns>
        public ErrorDto InvTranRequisicion_Insertar(
            int CodEmpresa,
            TranRequisicionGuardarRequest? request)
        {
            if (request is null)
            {
                return DbHelper.ErrorResponse(
                    "Los datos de la requisici&oacute;n son requeridos.",
                    -2);
            }

            if (string.IsNullOrWhiteSpace(request.cod_entsal))
            {
                return DbHelper.ErrorResponse(
                    "La causa de la requisici&oacute;n es requerida.",
                    -2);
            }

            if (string.IsNullOrWhiteSpace(request.genera_user))
            {
                return DbHelper.ErrorResponse(
                    "El usuario generador es requerido.",
                    -2);
            }

            var result = DbHelper.WithConn(
                InvTranRequisiciones_Portal_Crear(),
                CodEmpresa,
                connection =>
                {
                    connection.Open();
                    using var transaction = connection.BeginTransaction();

                    try
                    {
                        int consecutivo =
                            InvTranRequisiciones_Consecutivo_Obtener(
                                connection,
                                transaction);

                        connection.Execute(
                            """
                            INSERT INTO pv_requisiciones
                                (cod_requisicion, cod_entsal, genera_fecha,
                                 documento, notas, genera_user, estado,
                                 plantilla, cod_unidad, recibe_user,
                                 responsable_activo)
                            VALUES
                                (@CodRequisicion, @CodEntsal, GETDATE(),
                                 @Documento, @Notas, @GeneraUser, 'S',
                                 @Plantilla, @CodUnidad, @RecibeUser,
                                 @ResponsableActivo)
                            """,
                            new
                            {
                                CodRequisicion = consecutivo,
                                CodEntsal = request.cod_entsal.Trim(),
                                Documento = request.documento ?? string.Empty,
                                Notas = request.notas ?? string.Empty,
                                GeneraUser = request.genera_user.Trim(),
                                Plantilla = request.plantilla,
                                CodUnidad = InvTranRequisiciones_Texto_Opcional(request.cod_unidad),
                                RecibeUser = InvTranRequisiciones_Texto_Opcional(request.recibe_user),
                                ResponsableActivo = InvTranRequisiciones_Texto_Opcional(request.responsable_activo)
                            },
                            transaction);

                        if (request.productos is not null)
                        {
                            InvTranRequisiciones_Detalle_Reemplazar(
                                connection, transaction, consecutivo, request.productos);
                            InvTranRequisiciones_Activos_Vincular(
                                connection, transaction, consecutivo, request);
                        }

                        transaction.Commit();

                        return consecutivo.ToString(
                            "D10",
                            CultureInfo.InvariantCulture);
                    }
                    catch
                    {
                        transaction.Rollback();
                        throw;
                    }
                });

            return result.Code == 0
                ? DbHelper.OkResponse(result.Result ?? string.Empty)
                : DbHelper.ErrorResponse(
                    result.Description ?? "Error al insertar la requisici&oacute;n.",
                    result.Code.GetValueOrDefault(-1));
        }

        /// <summary>
        /// Actualiza el encabezado de una requisición solicitada.
        /// </summary>
        /// <param name="CodEmpresa">Código de empresa.</param>
        /// <param name="request">Datos de la requisición.</param>
        /// <param name="usuario">Usuario autenticado que guarda los cambios.</param>
        /// <returns>Resultado de la actualización.</returns>
        public ErrorDto InvTranRequisicion_Actualizar(
            int CodEmpresa,
            TranRequisicionGuardarRequest? request,
            string usuario)
        {
            if (request is null || request.cod_requisicion <= 0)
            {
                return DbHelper.ErrorResponse(
                    MensajeCodigoRequisicionRequerido,
                    -2);
            }

            if (string.IsNullOrWhiteSpace(request.cod_entsal))
            {
                return DbHelper.ErrorResponse(
                    "La causa de la requisici&oacute;n es requerida.",
                    -2);
            }

            string centroDestino = request.cod_unidad?.Trim() ?? string.Empty;
            return InvTranRequisiciones_Edicion_Ejecutar(
                CodEmpresa,
                request.cod_requisicion,
                usuario,
                centroDestino,
                (connection, transaction) =>
                {
                    connection.Execute(
                        """
                        UPDATE pv_requisiciones
                        SET cod_entsal = @CodEntsal,
                            genera_fecha = GETDATE(),
                            documento = @Documento,
                            notas = @Notas,
                            plantilla = @Plantilla,
                            cod_unidad = @CodUnidad,
                            recibe_user = @RecibeUser,
                            responsable_activo = @ResponsableActivo
                        WHERE cod_requisicion = @CodRequisicion
                          AND estado = 'S'
                        """,
                        new
                        {
                            CodRequisicion = request.cod_requisicion,
                            CodEntsal = request.cod_entsal.Trim(),
                            Documento = request.documento ?? string.Empty,
                            Notas = request.notas ?? string.Empty,
                            Plantilla = request.plantilla,
                            CodUnidad = centroDestino,
                            RecibeUser = InvTranRequisiciones_Texto_Opcional(request.recibe_user),
                            ResponsableActivo = InvTranRequisiciones_Texto_Opcional(request.responsable_activo)
                        },
                        transaction);

                    if (request.productos is not null)
                    {
                        InvTranRequisiciones_Detalle_Reemplazar(
                            connection, transaction, request.cod_requisicion, request.productos);
                        InvTranRequisiciones_Activos_Vincular(
                            connection, transaction, request.cod_requisicion, request);
                    }

                    return DbHelper.OkResponse("Requisición actualizada correctamente.");
                });
        }

        /// <summary>
        /// Elimina una requisición y su detalle mediante el endpoint existente.
        /// </summary>
        /// <param name="CodEmpresa">Código de empresa.</param>
        /// <param name="CodRequisicion">Código de requisición.</param>
        /// <returns>Resultado de la eliminación.</returns>
        public ErrorDto InvTranRequesicion_Eliminar(
            int CodEmpresa,
            int CodRequisicion)
        {
            if (CodRequisicion <= 0)
            {
                return DbHelper.ErrorResponse(
                    MensajeCodigoRequisicionRequerido,
                    -2);
            }

            var result = DbHelper.WithConn(
                InvTranRequisiciones_Portal_Crear(),
                CodEmpresa,
                connection =>
                {
                    connection.Open();
                    using var transaction = connection.BeginTransaction();

                    try
                    {
                        connection.Execute(
                            """
                            DELETE FROM pv_requi_detalle
                            WHERE cod_requisicion = @CodRequisicion
                            """,
                            new { CodRequisicion },
                            transaction);

                        InvTranRequisiciones_Activos_Liberar(connection, transaction, CodRequisicion);

                        int afectados = connection.Execute(
                            """
                            DELETE FROM pv_requisiciones
                            WHERE cod_requisicion = @CodRequisicion
                            """,
                            new { CodRequisicion },
                            transaction);

                        transaction.Commit();
                        return afectados;
                    }
                    catch
                    {
                        transaction.Rollback();
                        throw;
                    }
                });

            if (result.Code != 0)
            {
                return DbHelper.ErrorResponse(
                    result.Description ?? "Error al eliminar la requisici&oacute;n.",
                    result.Code.GetValueOrDefault(-1));
            }

            return result.Result > 0
                ? DbHelper.OkResponse(
                    "Requisici&oacute;n eliminada correctamente.")
                : DbHelper.ErrorResponse(
                    "No se encontr&oacute; la requisici&oacute;n.",
                    -2);
        }

        /// <summary>
        /// Reemplaza el detalle de una requisición como lo hace VB6 al guardar.
        /// </summary>
        /// <param name="CodEmpresa">Código de empresa.</param>
        /// <param name="CodRequisicion">Código de requisición.</param>
        /// <param name="producLineas">Líneas visibles que se van a guardar.</param>
        /// <param name="usuario">Usuario autenticado que modifica el detalle.</param>
        /// <returns>Resultado del guardado.</returns>
        public ErrorDto InvRequesicionProduc_Insertar(
            int CodEmpresa,
            int CodRequisicion,
            List<InvReqProduc>? producLineas,
            string usuario)
        {
            if (CodRequisicion <= 0 || producLineas is null)
            {
                return DbHelper.ErrorResponse("Los datos del detalle son requeridos.", -2);
            }

            return InvTranRequisiciones_Edicion_Ejecutar(
                CodEmpresa,
                CodRequisicion,
                usuario,
                null,
                (connection, transaction) =>
                {
                    InvTranRequisiciones_Detalle_Reemplazar(connection, transaction, CodRequisicion, producLineas);
                    InvTranRequisiciones_Activos_Liberar(connection, transaction, CodRequisicion);
                    return DbHelper.OkResponse("Información guardada satisfactoriamente.");
                });
        }

        /// <summary>
        /// Elimina una línea mediante el endpoint existente.
        /// </summary>
        /// <param name="CodEmpresa">Código de empresa.</param>
        /// <param name="CodRequisicion">Código de requisición.</param>
        /// <param name="Linea">Número de línea.</param>
        /// <param name="usuario">Usuario autenticado que modifica el detalle.</param>
        /// <returns>Resultado de la eliminación.</returns>
        public ErrorDto InvRequisicionProduc_Eliminar(
            int CodEmpresa,
            int CodRequisicion,
            int Linea,
            string usuario)
        {
            if (CodRequisicion <= 0 || Linea <= 0)
            {
                return DbHelper.ErrorResponse(
                    "La requisici&oacute;n y la l&iacute;nea son requeridas.",
                    -2);
            }

            return InvTranRequisiciones_Edicion_Ejecutar(
                CodEmpresa,
                CodRequisicion,
                usuario,
                null,
                (connection, transaction) =>
                {
                    int afectadas = connection.Execute(
                        """
                        DELETE FROM pv_requi_detalle
                        WHERE cod_requisicion = @CodRequisicion
                          AND linea = @Linea
                        """,
                        new { CodRequisicion, Linea },
                        transaction);

                    InvTranRequisiciones_Activos_Liberar(connection, transaction, CodRequisicion);

                    return afectadas > 0
                        ? DbHelper.OkResponse("Línea de requisición eliminada correctamente.")
                        : DbHelper.ErrorResponse("No se encontró la línea de requisición.", -2);
                });
        }

        /// <summary>
        /// Reemplaza las líneas dentro de la transacción del encabezado.
        /// </summary>
        private static void InvTranRequisiciones_Detalle_Reemplazar(
            IDbConnection connection,
            IDbTransaction transaction,
            int CodRequisicion,
            List<InvReqProduc> producLineas)
        {
            InvTranRequisiciones_Detalle_Eliminar(connection, transaction, CodRequisicion);
            for (int indice = 0; indice < producLineas.Count; indice++)
            {
                InvReqProduc item = producLineas[indice];

                if (string.IsNullOrWhiteSpace(item.cod_producto)
                    || item.cantidad <= 0)
                {
                    continue;
                }

                InvTranRequisiciones_Detalle_Insertar(
                    connection,
                    transaction,
                    CodRequisicion,
                    indice + 1,
                    item);
            }
        }

        /// <summary>
        /// Valida la edición de una requisición existente y ejecuta el cambio en la misma transacción.
        /// </summary>
        private ErrorDto InvTranRequisiciones_Edicion_Ejecutar(
            int codEmpresa,
            int codRequisicion,
            string usuario,
            string? centroDestino,
            Func<IDbConnection, IDbTransaction, ErrorDto> editar)
        {
            var resultado = DbHelper.WithConn(
                InvTranRequisiciones_Portal_Crear(),
                codEmpresa,
                connection =>
                {
                    connection.Open();
                    using var transaction = connection.BeginTransaction();
                    var requisicion = connection.QueryFirstOrDefault<InvReqAutorizacionData>(
                        """
                        SELECT estado, RTRIM(cod_unidad) AS cod_unidad
                        FROM pv_requisiciones WITH (UPDLOCK, HOLDLOCK)
                        WHERE cod_requisicion = @CodRequisicion
                        """,
                        new { CodRequisicion = codRequisicion },
                        transaction);

                    if (requisicion?.estado != EstadoSolicitada)
                    {
                        return DbHelper.ErrorResponse("La requisición no existe o no está solicitada.", -2);
                    }

                    string? centroActual = requisicion.cod_unidad;
                    if (!InvTranRequisiciones_Edicion_TieneRol(
                            connection, transaction, usuario, centroActual))
                    {
                        return DbHelper.ErrorResponse(
                            "Se requiere Rol Líder en el centro de costo de la requisición para editarla.", -2);
                    }

                    if (centroDestino is not null
                        && !string.Equals(centroDestino, centroActual, StringComparison.Ordinal)
                        && !InvTranRequisiciones_Edicion_TieneRol(
                            connection, transaction, usuario, centroDestino))
                    {
                        return DbHelper.ErrorResponse(
                            "Se requiere Rol Líder en el centro de costo de destino.", -2);
                    }

                    var respuesta = editar(connection, transaction);
                    if (respuesta.Code == 0)
                    {
                        transaction.Commit();
                    }

                    return respuesta;
                });

            return resultado.Code == 0 && resultado.Result is not null
                ? resultado.Result
                : DbHelper.ErrorResponse(
                    resultado.Description ?? "Error al editar la requisición.",
                    resultado.Code.GetValueOrDefault(-1));
        }

        /// <summary>
        /// Comprueba el Rol Líder para el usuario y el centro indicados durante el guardado.
        /// </summary>
        private static bool InvTranRequisiciones_Edicion_TieneRol(
            IDbConnection connection,
            IDbTransaction transaction,
            string usuario,
            string? centro)
        {
            if (string.IsNullOrWhiteSpace(usuario) || string.IsNullOrWhiteSpace(centro))
            {
                return false;
            }

            return connection.ExecuteScalar<int?>(
                """
                SELECT TOP (1) 1
                FROM CORE_UENS_USUARIOS_ROLES WITH (HOLDLOCK)
                WHERE CORE_USUARIO = @Usuario
                  AND COD_UNIDAD = @Centro
                  AND ROL_LIDER = 1
                """,
                new { Usuario = usuario.Trim(), Centro = centro },
                transaction) == 1;
        }
    }
}
