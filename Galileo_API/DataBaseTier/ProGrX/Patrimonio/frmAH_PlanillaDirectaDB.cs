using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX;
using System.Data;

namespace Galileo_API.DataBaseTier.ProGrX.Patrimonio
{
    public partial class FrmAhPlanillaDirectaDB
    {

        private readonly PortalDB _portalDb;

        public FrmAhPlanillaDirectaDB(IConfiguration config)
        {
            _portalDb = new PortalDB(config);
        }

        /// <summary>
        /// Obtiene las instituciones activas para el proceso de planilla directa.
        /// </summary>
        public ErrorDto<List<DropDownListaGenericaModel>> Ah_PlanillaDirecta_Instituciones_Obtener(
            int codEmpresa)
        {
            const string sql = @"
                select
                    cast(COD_INSTITUCION as varchar(20)) as item,
                    '[' + rtrim(isnull(COD_DIVISA, '')) + ']  ' + rtrim(isnull(DESCRIPCION, '')) as descripcion
                from INSTITUCIONES
                where ACTIVA = 1
                order by COD_INSTITUCION;";

            var result = DbHelper.ExecuteListQuery<DropDownListaGenericaModel>(
                _portalDb,
                codEmpresa,
                sql);

            if (result.Code == 0 && result.Result != null)
            {
                result.Result.Insert(0, new DropDownListaGenericaModel
                {
                    item = "0",
                    descripcion = "TODOS"
                });
            }

            return result;
        }

        /// <summary>
        /// Obtiene los periodos de proceso disponibles para planilla directa.
        /// </summary>
        public ErrorDto<List<DropDownListaGenericaModel>> Ah_PlanillaDirecta_Periodos_Obtener(
            int codEmpresa)
        {
            const string sql = @"
;WITH Periodos AS (
    SELECT dbo.fxSIFPrmProcesoAnt(
               dbo.fxSIFPrmProcesoAnt(YEAR(dbo.MyGetdate()) * 100 + MONTH(dbo.MyGetdate()))
           ) AS item,
           0 AS Orden
    UNION ALL
    SELECT dbo.fxSIFPrmProcesoSig(item), Orden + 1
    FROM Periodos
    WHERE Orden < 12
)
SELECT CAST(item AS varchar(20)) AS item,
       CAST(item AS varchar(20)) AS descripcion
FROM Periodos
ORDER BY item;";

            return DbHelper.ExecuteListQuery<DropDownListaGenericaModel>(
                _portalDb,
                codEmpresa,
                sql);
        }

        /// <summary>
        /// Obtiene el número de comprobante sugerido para planilla directa.
        /// </summary>
        public ErrorDto<string> Ah_PlanillaDirecta_Comprobante_Obtener(
            int codEmpresa,
            int codInstitucion,
            int proceso,
            string tipoAporte)
        {
            using var conn = DbHelper.OpenConnection(_portalDb, codEmpresa);

            const string sql = @"
SELECT dbo.fxPat_Planillas_Comprobante(
    @Institucion,
    @Proceso,
    @Plan
) AS Result;";

            var comprobante = conn.QueryFirstOrDefault<string>(
                sql,
                new
                {
                    Institucion = codInstitucion,
                    Proceso = proceso,
                    Plan = Ah_PlanillaDirecta_NormalizarTipoAporteComprobante(tipoAporte)
                });

            return DbHelper.CreateOkResponse(comprobante ?? string.Empty);
        }

        /// <summary>
        /// Carga el lote de planilla directa y devuelve los registros consultados.
        /// </summary>
        public async Task<ErrorDto<List<FrmAhPlanillaDirectaCargadoDto>>> Ah_PlanillaDirecta_Cargado(
            int codEmpresa,
            FrmAhPlanillaDirectaCargadoRequest? request,
            Func<int, Task>? informarAvance = null)
        {
            var response = new List<FrmAhPlanillaDirectaCargadoDto>();
            var validacion = Ah_PlanillaDirecta_ValidarCargadoRequest(request, response);

            if (validacion != null)
            {
                return validacion;
            }

            const int tiempoEsperaSegundos = 600;

            const string sqlSube = @"
                exec spPAT_PlanillaDirecta_Sube
                    @Institucion,
                    @Documento,
                    @Proceso,
                    @Tipo,
                    @Cedula,
                    @Monto,
                    @Usuario,
                    @Linea,
                    @Inicializa,
                    @Nombre;";

            const string sqlConsulta = @"
                exec spPAT_PlanillaDirecta_Consulta
                    @Institucion,
                    @Documento,
                    @Proceso,
                    @Tipo,
                    @Usuario,
                    1,
                    @Nombre;";

            try
            {
                await using var conn = DbHelper.OpenConnection(_portalDb, codEmpresa);
                await conn.OpenAsync();

                if (Ah_PlanillaDirecta_EstaAplicada(conn, request!.num_doc.Trim()))
                {
                    return DbHelper.CreateErrorResponse(MensajeYaAplicada, -1, response);
                }

                await using var transaction = await conn.BeginTransactionAsync();

                try
                {
                    var tipoAporte = Ah_PlanillaDirecta_NormalizarTipoAporteProceso(request.tipo_aporte);

                    var relojAvance = System.Diagnostics.Stopwatch.StartNew();
                    for (var i = 0; i < request.registros.Count; i++)
                    {
                        var fila = request.registros[i];

                        await conn.ExecuteAsync(
                            sqlSube,
                            new
                            {
                                Institucion = request.cod_institucion,
                                Documento = request.num_doc.Trim(),
                                Proceso = request.proceso,
                                Tipo = tipoAporte,
                                Cedula = fila.llave_01.Trim(),
                                Monto = fila.monto_01,
                                Usuario = request.registro_usuario.Trim(),
                                Linea = i + 1,
                                Inicializa = i == 0 ? 1 : 0,
                                Nombre = fila.ref_01.Trim()
                            },
                            transaction: transaction,
                            commandTimeout: tiempoEsperaSegundos,
                            commandType: CommandType.Text);

                        var procesadas = i + 1;
                        if (informarAvance != null &&
                            (relojAvance.ElapsedMilliseconds >= 1000 || procesadas == request.registros.Count))
                        {
                            try
                            {
                                await informarAvance(procesadas);
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Trace.TraceWarning(
                                    "Se desactivó el avance de Planilla Directa tras un fallo del callback: {0}.",
                                    ex.GetType().Name);

                                informarAvance = null;
                            }
                            relojAvance.Restart();
                        }
                    }

                    var parametrosConsulta = new
                    {
                        Institucion = request.cod_institucion,
                        Documento = request.num_doc.Trim(),
                        Proceso = request.proceso,
                        Tipo = tipoAporte,
                        Usuario = request.registro_usuario.Trim(),
                        Nombre = request.archivo.Trim()
                    };

                    Task<IEnumerable<FrmAhPlanillaDirectaCargadoDto>> ConsultarCarga() =>
                        conn.QueryAsync<FrmAhPlanillaDirectaCargadoDto>(
                            sqlConsulta,
                            parametrosConsulta,
                            transaction: transaction,
                            commandTimeout: tiempoEsperaSegundos,
                            commandType: CommandType.Text);

                    // La consulta resuelve las cédulas alternas antes de buscar repetidos.
                    var cargados = await ConsultarCarga();

                    var omitidos = await conn.ExecuteScalarAsync<int>(
                        SqlOmitirRepetidos,
                        Ah_PlanillaDirecta_ParametrosDuplicados(
                            request.cod_institucion,
                            request.proceso,
                            request.tipo_aporte,
                            request.num_doc,
                            request.registro_usuario),
                        transaction: transaction,
                        commandTimeout: tiempoEsperaSegundos);

                    // Se vuelve a consultar para recalcular el resumen sin lo omitido.
                    response = (omitidos > 0 ? await ConsultarCarga() : cargados).ToList();

                    await transaction.CommitAsync();
                    return DbHelper.CreateOkResponse(response);
                }
                catch
                {
                    await transaction.RollbackAsync();
                    throw;
                }
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse(ex.Message, -1, response);
            }
        }

        /// <summary>
        /// Obtiene las inconsistencias del comprobante cargado.
        /// </summary>
        public ErrorDto<List<FrmAhPlanillaDirectaInconsistenciaDto>> Ah_PlanillaDirecta_Inconsistencias_Obtener(
            int codEmpresa,
            string numDoc)
        {
            var response = new List<FrmAhPlanillaDirectaInconsistenciaDto>();

            if (string.IsNullOrWhiteSpace(numDoc))
            {
                return DbHelper.CreateErrorResponse(
                    "Debe indicar el número de comprobante.",
                    -1,
                    response);
            }

            const string sql = @"
exec spPAT_PlanillaDirecta_Inconsistencias
    @Documento;";

            try
            {
                using var conn = DbHelper.OpenConnection(_portalDb, codEmpresa);

                response = conn.Query<FrmAhPlanillaDirectaInconsistenciaDto>(
                    sql,
                    new { Documento = numDoc.Trim() },
                    commandType: CommandType.Text).ToList();

                return DbHelper.CreateOkResponse(response);
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse(ex.Message, -1, response);
            }
        }

        /// <summary>
        /// Procesa la planilla directa cargada ejecutando el SP final del proceso.
        /// </summary>
        public ErrorDto<FrmAhPlanillaDirectaProcesarResponse> Ah_PlanillaDirecta_Procesar(
            int codEmpresa,
            FrmAhPlanillaDirectaProcesarRequest? request)
        {
            var response = new FrmAhPlanillaDirectaProcesarResponse();
            var validacion = Ah_PlanillaDirecta_ValidarProcesarRequest(request, response);

            if (validacion != null)
            {
                return validacion;
            }

            const int tiempoEsperaSegundos = 600;

            const string sqlConsecutivo = @"
update SIF_DOCUMENTOS
set CONSECUTIVO = isnull(CONSECUTIVO, 0) + 1
where TIPO_DOCUMENTO = 'PLA';";

            const string sqlProcesar = @"
exec spPAT_PlanillaDirecta_Procesa
    @Institucion,
    @Proceso,
    @Tipo,
    @Documento,
    @Usuario;";

            try
            {
                using var conn = DbHelper.OpenConnection(_portalDb, codEmpresa);
                conn.Open();

                using var transaction = conn.BeginTransaction();

                try
                {
                    var bloqueo = Ah_PlanillaDirecta_ValidarAntesDeAplicar(conn, transaction, request!);

                    if (bloqueo != null)
                    {
                        transaction.Rollback();
                        return DbHelper.CreateErrorResponse(bloqueo, -1, response);
                    }

                    conn.Execute(
                        sqlConsecutivo,
                        transaction: transaction,
                        commandTimeout: tiempoEsperaSegundos,
                        commandType: CommandType.Text);

                    var documentoGenerado = conn.QueryFirstOrDefault<FrmAhPlanillaDirectaProcesarSpDto>(
                        sqlProcesar,
                        new
                        {
                            Institucion = request.cod_institucion,
                            Proceso = request.proceso,
                            Tipo = Ah_PlanillaDirecta_NormalizarTipoAporteProceso(request.tipo_aporte),
                            Documento = request.num_doc.Trim(),
                            Usuario = request.registro_usuario.Trim()
                        },
                        transaction: transaction,
                        commandTimeout: tiempoEsperaSegundos,
                        commandType: CommandType.Text);

                    if (documentoGenerado == null)
                    {
                        throw new InvalidOperationException("El proceso no devolvió el documento generado.");
                    }

                    transaction.Commit();

                    response.accion = "PROCESAR";
                    response.mensaje = "Información actualizada satisfactoriamente.";
                    response.num_doc = documentoGenerado.NumDoc.Trim();
                    response.tipo_documento = documentoGenerado.TipoDoc.Trim();

                    return DbHelper.CreateOkResponse(response);
                }
                catch
                {
                    transaction.Rollback();
                    throw;
                }
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse(ex.Message, -1, response);
            }
        }

        private const string MensajeSolicitudRequerida = "La solicitud es requerida.";

        private const string MensajeYaAplicada =
            "Ya se aplico una planilla con esta fecha de proceso para la institución y el plan elegidos";

        /// <summary>
        /// Indica si el comprobante ya tiene transacción PLA aplicada. La planilla directa
        /// guarda el número en COD_TRANSACCION (la columna DOCUMENTO queda vacía).
        /// </summary>
        private static bool Ah_PlanillaDirecta_EstaAplicada(IDbConnection conn, string numDoc)
        {
            const string sql = @"
select count(*)
from sif_transacciones
where Tipo_Documento = 'PLA'
  and COD_TRANSACCION = @Documento;";

            return conn.ExecuteScalar<int>(sql, new { Documento = numDoc }) > 0;
        }

        private static ErrorDto<List<FrmAhPlanillaDirectaCargadoDto>>? Ah_PlanillaDirecta_ValidarCargadoRequest(
    FrmAhPlanillaDirectaCargadoRequest? request,
    List<FrmAhPlanillaDirectaCargadoDto> response)
        {
            if (request == null)
            {
                return DbHelper.CreateErrorResponse(MensajeSolicitudRequerida, -1, response);
            }

            var mensajeBase = Ah_PlanillaDirecta_ValidarRequestBase(
                request.cod_institucion,
                request.proceso,
                request.num_doc,
                request.registro_usuario);

            if (!string.IsNullOrWhiteSpace(mensajeBase))
            {
                return DbHelper.CreateErrorResponse(mensajeBase, -1, response);
            }

            if (request.registros == null || request.registros.Count == 0)
            {
                return DbHelper.CreateErrorResponse("No existen registros para cargar.", -1, response);
            }

            for (var i = 0; i < request.registros.Count; i++)
            {
                var fila = request.registros[i];

                if (string.IsNullOrWhiteSpace(fila.llave_01))
                {
                    return DbHelper.CreateErrorResponse($"La cédula es requerida en la fila {i + 1}.", -1, response);
                }

                if (string.IsNullOrWhiteSpace(fila.ref_01))
                {
                    return DbHelper.CreateErrorResponse($"El nombre es requerido en la fila {i + 1}.", -1, response);
                }

                if (fila.monto_01 == 0)
                {
                    return DbHelper.CreateErrorResponse($"El monto debe ser diferente de cero en la fila {i + 1}.", -1, response);
                }
            }

            return null;
        }

        private static string? Ah_PlanillaDirecta_ValidarRequestBase(
            int codInstitucion,
            int proceso,
            string? numDoc,
            string? registroUsuario)
        {
            if (codInstitucion <= 0)
            {
                return "La institución es requerida.";
            }

            if (proceso <= 0)
            {
                return "El período es requerido.";
            }

            if (string.IsNullOrWhiteSpace(numDoc))
            {
                return "El comprobante es requerido.";
            }

            if (string.IsNullOrWhiteSpace(registroUsuario))
            {
                return "El usuario es requerido.";
            }

            return null;
        }

        private static ErrorDto<FrmAhPlanillaDirectaProcesarResponse>? Ah_PlanillaDirecta_ValidarProcesarRequest(
    FrmAhPlanillaDirectaProcesarRequest? request,
    FrmAhPlanillaDirectaProcesarResponse response)
        {
            if (request == null)
            {
                return DbHelper.CreateErrorResponse(MensajeSolicitudRequerida, -1, response);
            }

            var mensajeBase = Ah_PlanillaDirecta_ValidarRequestBase(
                request.cod_institucion,
                request.proceso,
                request.num_doc,
                request.registro_usuario);

            if (!string.IsNullOrWhiteSpace(mensajeBase))
            {
                return DbHelper.CreateErrorResponse(mensajeBase, -1, response);
            }

            return null;
        }

        private static string Ah_PlanillaDirecta_NormalizarTipoAporteComprobante(string? tipoAporte)
        {
            var tipo = (tipoAporte ?? string.Empty).Trim().ToUpperInvariant();

            return tipo switch
            {
                "OBR" or "OBRERO" or "O" => "OBR",
                "PAT" or "PATRONAL" or "P" => "PAT",
                "CAP" or "CAPITALIZACION" or "CAPITALIZACIÓN" or "C" => "CAP",
                _ => "OBR"
            };
        }

        private static string Ah_PlanillaDirecta_NormalizarTipoAporteProceso(string? tipoAporte)
        {
            var tipo = (tipoAporte ?? string.Empty).Trim().ToUpperInvariant();

            return tipo switch
            {
                "OBR" or "OBRERO" or "O" => "O",
                "PAT" or "PATRONAL" or "P" => "P",
                "CAP" or "CAPITALIZACION" or "CAPITALIZACIÓN" or "C" => "C",
                _ => "O"
            };
        }

    }
}
