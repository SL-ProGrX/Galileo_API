using Dapper;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX_EstudioCrd;
using System.Collections.Generic;
using System.Data;

namespace Galileo_API.DataBaseTier.ProGrX_EstudioCrd
{
    public partial class FrmPreaEstudiov2DB
    {
        /// <summary>
        /// Obtiene el estado actual del expediente desde la base de datos.
        /// Se utiliza como validación defensiva antes de ejecutar operaciones
        /// que dependen del estado (Abandonar, Adjuntos, Oficina, etc.).
        /// </summary>
        /// <param name="connection">Conexión activa a la BD.</param>
        /// <param name="codPreanalisis">Código del preanálisis/expediente.</param>
        /// <returns>Código del estado (ej: "R", "P", "A", "D", "B") o null si no existe.</returns>
        private string? ObtenerEstadoExpediente(System.Data.IDbConnection connection, string codPreanalisis)
        {
            return connection.QueryFirstOrDefault<string>(
                "SELECT Estado FROM CRD_PREA_PREANALISIS WHERE cod_preanalisis = @Expediente",
                new { Expediente = codPreanalisis }
            );
        }

        /// <summary>
        /// Verifica si el expediente es un sub-expediente (contiene guión "-").
        /// En VB6: fxSelectItemSubExpediente = "S" cuando el expediente contiene "-".
        /// </summary>
        /// <param name="codPreanalisis">Código del preanálisis/expediente.</param>
        /// <returns>true si es sub-expediente, false si es principal.</returns>
        private static bool EsSubExpediente(string codPreanalisis)
        {
            return codPreanalisis.Contains('-');
        }

        /// <summary>
        /// VB6: fxValidaFormalizacion -> SELECT dbo.fxCrdPreaFormalizacionValida(expediente).
        /// </summary>
        private static bool EstaFormalizado(IDbConnection connection, string codPreanalisis)
        {
            var valida = connection.QueryFirstOrDefault<int?>(
                "SELECT dbo.fxCrdPreaFormalizacionValida(@Expediente)",
                new { Expediente = codPreanalisis }
            );

            return valida.GetValueOrDefault() == 1;
        }

        /// <summary>
        /// VB6: fxExistenFiadores (frmPreaEstudiov2.frm ~11050). Cuenta los
        /// sub-expedientes (fiadores) ligados a un expediente principal.
        /// </summary>
        public int ContarFiadoresRegistrados(IDbConnection connection, string expedientePadre)
        {
            return connection.QueryFirstOrDefault<int>(
                @"SELECT COUNT(*)
                  FROM CRD_PREA_PREANALISIS
                  WHERE COD_PREANALISIS_REF = @ExpedientePadre",
                new { ExpedientePadre = expedientePadre }
            );
        }

        /// <summary>
        /// Navega al expediente siguiente o anterior según el scroll_code.
        /// 0 = anterior, 1 = siguiente.
        /// </summary>
        public ErrorDto<FrmPreaEstudiov2ScrollResponse> Prea_frmPreaEstudiov2_Scroll(
            int codEmpresa,
            FrmPreaEstudiov2ScrollRequest request)
        {
            var response = new ErrorDto<FrmPreaEstudiov2ScrollResponse>
            {
                Code = 0,
                Description = "Ok",
                Result = new FrmPreaEstudiov2ScrollResponse()
            };

            try
            {
                using var connection = _portalDb.CreateConnection(codEmpresa);

                var current = request.cod_preanalisis?.Trim() ?? string.Empty;
                var isEmpty = string.IsNullOrEmpty(current);

                switch (request.scroll_code)
                {
                    case 0:
                        if (isEmpty) current = "99999999999";
                        break;
                    case 1:
                        if (isEmpty) current = "0";
                        break;
                    default:
                        response.Code = -1;
                        response.Description = "Código de navegación inválido.";
                        return response;
                }

                var sql = request.scroll_code == 0
                    ? @"SELECT TOP 1 cod_preanalisis 
                        FROM CRD_PREA_PREANALISIS 
                        WHERE TIPO_PREANALISIS = 'E' 
                        AND cod_preanalisis < @Current
                        AND TRY_CAST(cod_preanalisis AS BIGINT) IS NOT NULL 
                        ORDER BY TRY_CAST(cod_preanalisis AS BIGINT) DESC"
                    : @"SELECT TOP 1 cod_preanalisis 
                        FROM CRD_PREA_PREANALISIS 
                        WHERE TIPO_PREANALISIS = 'E' 
                        AND cod_preanalisis > @Current
                        AND TRY_CAST(cod_preanalisis AS BIGINT) IS NOT NULL 
                        ORDER BY TRY_CAST(cod_preanalisis AS BIGINT) DESC";

                var result = connection.QueryFirstOrDefault<string>(
                    sql,
                    new { Current = current }
                );

                response.Result = new FrmPreaEstudiov2ScrollResponse
                {
                    cod_preanalisis = result ?? string.Empty
                };

                return response;
            }
            catch (Exception ex)
            {
                response.Code = -1;
                response.Description = ex.Message;
                response.Result = new FrmPreaEstudiov2ScrollResponse();
                return response;
            }
        }

        /// <summary>
        /// Guarda observaciones del expediente. Fiel a VB6 sbGuardaObservaciones
        /// (frmPreaEstudiov2.frm línea ~15116): clsEntidad.tablaName = "spCRDPreaObservaciones"
        /// → EXEC spCRDPreaObservaciones_M &lt;expediente&gt;, &lt;analista&gt;, &lt;comite&gt;, &lt;jd&gt;.
        /// El SP actualiza los 3 campos juntos, por lo que primero se leen los valores
        /// actuales y solo se sobrescribe el campo correspondiente a request.tipo
        /// ('A' Analista / 'C' Comité / 'J' Junta Directiva — optObservacion 0/1/2).
        /// </summary>
        public ErrorDto<string> Prea_frmPreaEstudiov2_Observaciones_Guardar(
            int codEmpresa,
            FrmPreaEstudiov2ObservacionesRequest request)
        {
            var response = new ErrorDto<string>
            {
                Code = 0,
                Description = "Ok",
                Result = string.Empty
            };

            try
            {
                using var connection = _portalDb.CreateConnection(codEmpresa);

                var expediente = request.cod_preanalisis.Trim();
                var estado = connection.QueryFirstOrDefault<string>(
                    "SELECT Estado FROM CRD_PREA_PREANALISIS WHERE cod_Preanalisis = @Expediente",
                    new { Expediente = expediente });

                if (estado == "A" || estado == "D")
                {
                    response.Code = -1;
                    response.Description = "No es posible realizar cambios en las observaciones del expediente seleccionado.";
                    return response;
                }

                var actualRow = connection.QueryFirstOrDefault(
                    "select OBSERVACION_ANALISTA, OBSERVACION_COMITE, OBSERVACION_JD" +
                    " from CRD_PREA_PREANALISIS where cod_Preanalisis = @Expediente",
                    new { Expediente = expediente }
                ) as IDictionary<string, object>;

                var dict = actualRow is null
                    ? new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, object>(actualRow, StringComparer.OrdinalIgnoreCase);

                var analista = GetString(dict, "OBSERVACION_ANALISTA");
                var comite = GetString(dict, "OBSERVACION_COMITE");
                var jd = GetString(dict, "OBSERVACION_JD");

                var nuevoValor = (request.observaciones ?? string.Empty).Trim();

                switch ((request.tipo ?? string.Empty).Trim().ToUpperInvariant())
                {
                    case "A":
                        analista = nuevoValor;
                        break;
                    case "C":
                        comite = nuevoValor;
                        break;
                    case "J":
                        jd = nuevoValor;
                        break;
                    default:
                        response.Code = -1;
                        response.Description = "Tipo de observación inválido (use 'A', 'C' o 'J').";
                        return response;
                }

                const string sql = "EXEC spCRDPreaObservaciones_M @Expediente, @Analista, @Comite, @Jd";
                connection.Execute(sql, new { Expediente = expediente, Analista = analista, Comite = comite, Jd = jd });

                response.Result = "La información se registró correctamente.";
                return response;
            }
            catch (Exception ex)
            {
                response.Code = -1;
                response.Description = ex.Message;
                response.Result = string.Empty;
                return response;
            }
        }

        /// <summary>
        /// Asigna comité resolutivo al expediente. Fiel a VB6 (frmPreaEstudiov2.frm línea
        /// ~12840, botón de asignar comité): valida con spCrdPrea_Comite_Asigna_Valida
        /// (liquidez, máximo del comité, etiquetas, justificación de edad), determina el
        /// nuevo estado según Tipo_Aprobacion ('E' Ejecutivo → RECI/editable, 'M' Mancomunado
        /// → PRCO), ejecuta spCrdPreaGestionaComiteResolutivo y, solo si es Mancomunado,
        /// registra la bitácora vía spCrdPreaGuardaBitacoraElevacionComite.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa activa.</param>
        /// <param name="request">Expediente, comité y usuario que realizan la asignación.</param>
        /// <returns>Resultado de la asignación y tipo de aprobación del comité.</returns>
        public ErrorDto<FrmPreaEstudiov2ComiteAsignarResponse> Prea_frmPreaEstudiov2_Comite_Asignar(
            int codEmpresa,
            FrmPreaEstudiov2ComiteAsignarRequest request)
        {
            var response = new ErrorDto<FrmPreaEstudiov2ComiteAsignarResponse>
            {
                Code = 0,
                Description = "Ok",
                Result = new FrmPreaEstudiov2ComiteAsignarResponse()
            };

            try
            {
                using var connection = _portalDb.CreateConnection(codEmpresa);

                var exp = request.cod_preanalisis.Trim();
                var comite = request.comite?.Trim() ?? string.Empty;

                const string sqlOficina = @"
                    SELECT COUNT(*)
                    FROM dbo.CRD_PREA_PREANALISIS P
                    INNER JOIN dbo.SIF_OFICINAS O ON O.COD_OFICINA = P.COD_OFICINA
                    WHERE P.COD_PREANALISIS = @Expediente AND O.ESTADO = 1
                      AND P.COD_OFICINA = @Oficina";
                if (string.IsNullOrWhiteSpace(request.cod_oficina) ||
                    connection.ExecuteScalar<int>(sqlOficina, new { Expediente = exp, Oficina = request.cod_oficina.Trim() }) == 0)
                {
                    response.Code = -1;
                    response.Description = "Seleccione una oficina activa en Salarios y guarde el cambio antes de asignar el comité.";
                    return response;
                }

                var configuracionComite = connection.QueryFirstOrDefault<(bool RequiereAdjunto, bool ApruebaPantallaPrincipal)>(
                    @"select cast(isnull(ADJUNTO_OBLIGATORIO,0) as bit) RequiereAdjunto,
                             cast(isnull(APRUEBA_PANTALLA_PRINCIPAL,0) as bit) ApruebaPantallaPrincipal
                      from COMITES where ID_COMITE = @Comite",
                    new { Comite = comite });
                if (configuracionComite.RequiereAdjunto)
                {
                    var tieneAdjuntos = connection.QueryFirstOrDefault<int>(
                        "select count(1) from CRD_PREA_V2_ADJUNTOS where ID_EXPEDIENTE = @Expediente",
                        new { Expediente = exp }) > 0;
                    if (!tieneAdjuntos)
                    {
                        response.Code = -1;
                        response.Description = "El comité seleccionado requiere adjuntar la documentación obligatoria antes de asignarlo.";
                        return response;
                    }
                }

                var validacionRow = connection.QueryFirstOrDefault(
                    "EXEC spCrdPrea_Comite_Asigna_Valida @Expediente, @Comite",
                    new { Expediente = exp, Comite = comite }
                ) as IDictionary<string, object>;

                if (validacionRow is null)
                {
                    response.Code = -1;
                    response.Description = "No se pudo validar la asignación del comité.";
                    response.Result = new FrmPreaEstudiov2ComiteAsignarResponse();
                    return response;
                }

                var dict = new Dictionary<string, object>(validacionRow, StringComparer.OrdinalIgnoreCase);
                var mensajeValidacion = GetString(dict, "Mensaje");

                // El historial visible de Galileo y ProGrX se obtiene con
                // spCrdPreaGetHistorial. En algunos datos migrados el procedimiento de
                // comité no reconoce la etiqueta aunque esta ya exista en ese historial.
                // Solo se omite ese mensaje puntual cuando se confirma un código de
                // etiqueta real; cualquier otra validación conserva su bloqueo.
                if (EsValidacionEtiquetaFaltante(mensajeValidacion) && TieneEtiquetaHistorial(connection, exp))
                {
                    mensajeValidacion = string.Empty;
                }

                if (!string.IsNullOrEmpty(mensajeValidacion))
                {
                    response.Code = -1;
                    response.Description = mensajeValidacion;
                    response.Result = new FrmPreaEstudiov2ComiteAsignarResponse();
                    return response;
                }

                var tipoAprobacion = GetString(dict, "Tipo_Aprobacion");
                var apruebaPantallaPrincipal = configuracionComite.ApruebaPantallaPrincipal;

                string nuevoEstado;
                int indicadorEditable = 0;

                switch (tipoAprobacion)
                {
                    case "E":
                        nuevoEstado = "RECI";
                        indicadorEditable = 1;
                        break;
                    case "M":
                        nuevoEstado = "PRCO";
                        break;
                    default:
                        nuevoEstado = string.Empty;
                        break;
                }

                const string sql = @"EXEC spCrdPreaGestionaComiteResolutivo
                    @Comite, @Expediente, @NuevoEstado, @IndicadorEditable, @pUsuario = @Usuario";
                connection.Execute(sql, new
                {
                    Comite = comite,
                    Expediente = exp,
                    NuevoEstado = nuevoEstado,
                    IndicadorEditable = indicadorEditable,
                    Usuario = (request.usuario ?? string.Empty).Trim()
                });

                if (tipoAprobacion == "M")
                {
                    var usuario = (request.usuario ?? string.Empty).Trim();
                    var comiteDesc = (request.comite_desc ?? string.Empty).Trim();
                    var nota = $"ELEVADO AL COMITE: {comite}-{comiteDesc} Fecha envio: {DateTime.Now}";

                    const string bitacoraSql = @"EXEC spCrdPreaGuardaBitacoraElevacionComite
                        @Expediente, @Usuario, @Comite, @Nota";
                    connection.Execute(bitacoraSql, new
                    {
                        Expediente = exp,
                        Usuario = usuario,
                        Comite = comite,
                        Nota = nota
                    });
                }

                response.Result = new FrmPreaEstudiov2ComiteAsignarResponse
                {
                    comite = comite,
                    asignado = true,
                    mensaje = "Comité asignado correctamente.",
                    tipo_aprobacion = tipoAprobacion,
                    aprueba_pantalla_principal = apruebaPantallaPrincipal
                };

                return response;
            }
            catch (Exception ex)
            {
                response.Code = -1;
                response.Description = ex.Message;
                response.Result = new FrmPreaEstudiov2ComiteAsignarResponse();
                return response;
            }
        }

        /// <summary>
        /// Determina si el mensaje corresponde exclusivamente a la validación de etiqueta mínima.
        /// </summary>
        /// <param name="mensaje">Mensaje devuelto por spCrdPrea_Comite_Asigna_Valida.</param>
        /// <returns>Verdadero cuando el mensaje solicita al menos una etiqueta en el historial.</returns>
        private static bool EsValidacionEtiquetaFaltante(string mensaje)
        {
            return mensaje.Contains("etiqueta", StringComparison.OrdinalIgnoreCase) &&
                   (mensaje.Contains("al menos", StringComparison.OrdinalIgnoreCase) ||
                    mensaje.Contains("historial", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Confirma que el historial ejecutivo contenga una etiqueta con código válido.
        /// </summary>
        /// <param name="connection">Conexión activa de la empresa.</param>
        /// <param name="expediente">Código del estudio de crédito.</param>
        /// <returns>Verdadero cuando spCrdPreaGetHistorial devuelve al menos una etiqueta.</returns>
        private static bool TieneEtiquetaHistorial(IDbConnection connection, string expediente)
        {
            var parameters = new DynamicParameters();
            parameters.Add("@COD_PREANANLISIS", expediente, DbType.String);

            return connection.Query(
                    "spCrdPreaGetHistorial",
                    parameters,
                    commandType: CommandType.StoredProcedure)
                .Select(MapHistorialEtiqueta)
                .Any(item => !string.IsNullOrWhiteSpace(item.cod_etiqueta));
        }

        /// <summary>
        /// Copia un expediente existente.
        /// </summary>
        public ErrorDto<FrmPreaEstudiov2CopiarResponse> Prea_frmPreaEstudiov2_Copiar(
            int codEmpresa,
            FrmPreaEstudiov2CopiarRequest request)
        {
            var response = new ErrorDto<FrmPreaEstudiov2CopiarResponse>
            {
                Code = 0,
                Description = "Ok",
                Result = new FrmPreaEstudiov2CopiarResponse()
            };

            try
            {
                using var connection = _portalDb.CreateConnection(codEmpresa);

                var parameters = new DynamicParameters();
                parameters.Add("@Expediente", request.cod_preanalisis_origen.Trim(), DbType.String);
                parameters.Add("@Usuario", request.usuario?.Trim() ?? string.Empty, DbType.String);

                var nuevoExpediente = connection.QueryFirstOrDefault<string>(
                    "spCrd_Prea_Expediente_Copia",
                    parameters,
                    commandType: CommandType.StoredProcedure
                );

                response.Result = new FrmPreaEstudiov2CopiarResponse
                {
                    cod_preanalisis_nuevo = nuevoExpediente ?? string.Empty,
                    mensaje = "Expediente copiado correctamente."
                };

                return response;
            }
            catch (Exception ex)
            {
                response.Code = -1;
                response.Description = ex.Message;
                response.Result = new FrmPreaEstudiov2CopiarResponse();
                return response;
            }
        }

        /// <summary>
        /// Solicita el estado del expediente.
        /// </summary>
        public ErrorDto<FrmPreaEstudiov2SolicitarResponse> Prea_frmPreaEstudiov2_Solicitar(
            int codEmpresa,
            FrmPreaEstudiov2SolicitarRequest request)
        {
            var response = new ErrorDto<FrmPreaEstudiov2SolicitarResponse>
            {
                Code = 0,
                Description = "Ok",
                Result = new FrmPreaEstudiov2SolicitarResponse()
            };

            try
            {
                using var connection = _portalDb.CreateConnection(codEmpresa);
                connection.Open();

                var usuario = request.usuario?.Trim() ?? string.Empty;
                var autorizado = connection.QueryFirstOrDefault<int>(
                    @"select count(1) from CRD_PREA_AUTORIZADORES_ESTADO
                      where USUARIO = @Usuario and ACTIVO = 1",
                    new { Usuario = usuario }) > 0;
                if (!autorizado)
                {
                    response.Code = -1;
                    response.Description = "El usuario actual no está autorizado para devolver expedientes pendientes.";
                    return response;
                }

                var resultadoSp = connection.QueryFirstOrDefault<FrmPreaEstudiov2SolicitarSpResult>(
                    "spCrd_Prea_Estado_Solicitado",
                    new { Expediente = request.cod_preanalisis.Trim(), Usuario = usuario },
                    commandType: CommandType.StoredProcedure);

                if (resultadoSp is null)
                {
                    response.Code = -1;
                    response.Description = "El procedimiento no devolvió un resultado.";
                    return response;
                }

                if (resultadoSp.Pass != 1)
                {
                    var mensajeError = resultadoSp.Mensaje?.Trim() ?? string.Empty;

                    response.Code = -1;
                    response.Description = mensajeError;
                    response.Result = new FrmPreaEstudiov2SolicitarResponse
                    {
                        pass = resultadoSp.Pass,
                        cod_preanalisis = request.cod_preanalisis.Trim(),
                        mensaje = mensajeError
                    };
                    return response;
                }

                connection.Execute(
                    @"update CRD_PREA_PREANALISIS
                      set ESTADO = 'R', COD_ESTADO_V2 = 'RECI'
                      where COD_PREANALISIS = @Expediente",
                    new { Expediente = request.cod_preanalisis.Trim() });

                response.Result = new FrmPreaEstudiov2SolicitarResponse
                {
                    pass = resultadoSp.Pass,
                    cod_preanalisis = request.cod_preanalisis.Trim(),
                    estado = "R",
                    estado_desc = "Recibido",
                    mensaje = resultadoSp.Mensaje?.Trim() ?? string.Empty
                };

                return response;
            }
            catch (Exception ex)
            {
                response.Code = -1;
                response.Description = ex.Message;
                response.Result = new FrmPreaEstudiov2SolicitarResponse();
                return response;
            }
        }

        /// <summary>
        /// Guarda una incapacidad del expediente.
        /// </summary>
        /// <summary>
        /// Guarda la lista de incapacidades del expediente.
        /// VB6: sbIncapacidades_Guardar (frmPreaEstudiov2.frm línea ~13806):
        ///   1. EXEC spCrdPreaEliminarIncapacidades '&lt;expediente&gt;'
        ///   2. Por cada fila: EXEC spCrdPreaGeneraIncapacidades '&lt;expediente&gt;',
        ///      &lt;dias&gt;, '&lt;desde&gt;', '&lt;hasta&gt;', &lt;orden&gt; (dias = (hasta-desde).Days + 1)
        /// Devuelve la lista recargada, igual que Prea_frmPreaEstudiov2_TablaSalarios_Guardar.
        /// </summary>
        public ErrorDto<List<FrmPreaEstudiov2IncapacidadDto>> Prea_frmPreaEstudiov2_Incapacidades_Guardar(
            int codEmpresa,
            FrmPreaEstudiov2IncapacidadGuardarRequest request)
        {
            var response = new ErrorDto<List<FrmPreaEstudiov2IncapacidadDto>>
            {
                Code = 0,
                Description = "Ok",
                Result = []
            };

            var codPreanalisis = (request.cod_preanalisis ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(codPreanalisis))
            {
                response.Code = -1;
                response.Description = "Debe indicar el expediente.";
                return response;
            }

            try
            {
                using var connection = _portalDb.CreateConnection(codEmpresa);
                connection.Open();

                connection.Execute(
                    "spCrdPreaEliminarIncapacidades",
                    new { COD_PREANALISIS = codPreanalisis },
                    commandType: CommandType.StoredProcedure
                );

                var orden = 0;
                foreach (var incapacidad in request.incapacidades ?? [])
                {
                    orden++;
                    var dias = (incapacidad.hasta - incapacidad.desde).Days + 1;

                    connection.Execute(
                        "spCrdPreaGeneraIncapacidades",
                        new
                        {
                            COD_PREANALISIS = codPreanalisis,
                            Dias = dias,
                            Desde = incapacidad.desde.ToString("yyyy-MM-dd"),
                            Hasta = incapacidad.hasta.ToString("yyyy-MM-dd"),
                            Orden = orden
                        },
                        commandType: CommandType.StoredProcedure
                    );
                }

                response.Result = ObtenerIncapacidades(connection, codPreanalisis);
                return response;
            }
            catch (Exception ex)
            {
                response.Code = -1;
                response.Description = ex.Message;
                response.Result = [];
                return response;
            }
        }

        /// <summary>
        /// Elimina incapacidades del expediente.
        /// </summary>
        public ErrorDto<string> Prea_frmPreaEstudiov2_Incapacidades_Eliminar(
            int codEmpresa,
            string cod_preanalisis)
        {
            var response = new ErrorDto<string>
            {
                Code = 0,
                Description = "Ok",
                Result = string.Empty
            };

            try
            {
                using var connection = _portalDb.CreateConnection(codEmpresa);
                connection.Open();

                connection.Execute(
                    "spCrdPreaEliminarIncapacidades",
                    new { COD_PREANALISIS = cod_preanalisis.Trim() },
                    commandType: CommandType.StoredProcedure
                );

                response.Result = "Incapacidades eliminadas correctamente.";
                return response;
            }
            catch (Exception ex)
            {
                response.Code = -1;
                response.Description = ex.Message;
                response.Result = string.Empty;
                return response;
            }
        }

        /// <summary>
        /// Guarda (inserta o modifica) un extra del expediente. Fiel a VB6 fxExtras_Inserta /
        /// fxExtras_Modifica (frmPreaEstudiov2.frm líneas ~15829/~15897), que usan
        /// clsEntidad.tablaName = "spCRDPreaDETALLE_EXTRAS" → EXEC spCRDPreaDETALLE_EXTRAS_A/_M
        /// &lt;idx&gt;, &lt;expediente&gt;, &lt;codExtras&gt;, &lt;monto&gt; (idx = 0 para insertar).
        /// </summary>
        public ErrorDto<string> Prea_frmPreaEstudiov2_Extras_Guardar(
            int codEmpresa,
            FrmPreaEstudiov2ExtraGuardarRequest request)
        {
            var response = new ErrorDto<string>
            {
                Code = 0,
                Description = "Ok",
                Result = string.Empty
            };

            try
            {
                using var connection = _portalDb.CreateConnection(codEmpresa);

                var exp = request.cod_preanalisis.Trim();
                var codExtras = (request.cod_extras ?? string.Empty).Trim();
                var esNuevo = request.idx <= 0;
                const string sqlAgregar = "EXEC spCRDPreaDETALLE_EXTRAS_A @Idx, @Expediente, @CodExtras, @Monto";
                const string sqlModificar = "EXEC spCRDPreaDETALLE_EXTRAS_M @Idx, @Expediente, @CodExtras, @Monto";
                var sql = esNuevo ? sqlAgregar : sqlModificar;
                connection.Execute(sql, new
                {
                    request.idx,
                    Expediente = exp,
                    CodExtras = codExtras,
                    request.monto
                });

                response.Result = "Extra guardado correctamente.";
                return response;
            }
            catch (Exception ex)
            {
                response.Code = -1;
                response.Description = ex.Message;
                response.Result = string.Empty;
                return response;
            }
        }

        /// <summary>
        /// Elimina un extra del expediente. Fiel a VB6 fxExtras_Borrar (frmPreaEstudiov2.frm
        /// línea ~15948): clsEntidad.tablaName = "spCRDPreaDETALLE_EXTRAS" →
        /// EXEC spCRDPreaDETALLE_EXTRAS_B &lt;idx&gt;, &lt;expediente&gt;.
        /// </summary>
        public ErrorDto<string> Prea_frmPreaEstudiov2_Extras_Borrar(
            int codEmpresa,
            FrmPreaEstudiov2ExtraBorrarRequest request)
        {
            var response = new ErrorDto<string>
            {
                Code = 0,
                Description = "Ok",
                Result = string.Empty
            };

            try
            {
                using var connection = _portalDb.CreateConnection(codEmpresa);

                const string sql = "EXEC spCRDPreaDETALLE_EXTRAS_B @Idx, @Expediente";
                connection.Execute(sql, new { request.idx, Expediente = request.cod_preanalisis.Trim() });

                response.Result = "Extra eliminado correctamente.";
                return response;
            }
            catch (Exception ex)
            {
                response.Code = -1;
                response.Description = ex.Message;
                response.Result = string.Empty;
                return response;
            }
        }
    }
}
