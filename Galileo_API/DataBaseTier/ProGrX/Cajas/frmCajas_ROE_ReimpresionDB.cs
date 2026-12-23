using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX.Cajas;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using System.Text;
using System.Data;

namespace Galileo_API.DataBaseTier.ProGrX.Cajas
{
    public class FrmCajasRoeReimpresionDB
    {
        private const string ReporteBoleta = "Cajas_ROE_Boleta";

        private readonly PortalDB _portalDb;
        private readonly MReportingServicesDB _reporting;

        public FrmCajasRoeReimpresionDB(IConfiguration config)
        {
            _portalDb = new PortalDB(config);
            _reporting = new MReportingServicesDB(config);
        }

        /// <summary>
        /// Genera las boletas de los ROE indicados y las une en un solo PDF.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa.</param>
        /// <param name="request">ROE a imprimir y datos del encabezado del reporte.</param>
        /// <returns>Bytes del PDF combinado.</returns>
        public ErrorDto<byte[]> CajasRoe_Boletas_Lote(int codEmpresa, CajasRoeBoletasLoteRequest request)
        {
            if (request.Roes.Count == 0)
            {
                return ErrorBoletas("No se recibieron ROE para generar el reporte.");
            }

            try
            {
                var pdfs = new List<byte[]>();

                foreach (var idRoe in request.Roes.Distinct())
                {
                    var reporte = _reporting.ReporteRDLC_v2(CrearReporteBoleta(codEmpresa, idRoe, request));

                    if (reporte is not FileContentResult { FileContents.Length: > 0 } archivo)
                    {
                        var detalle = ((reporte as ObjectResult)?.Value as ErrorDto)?.Description;
                        return ErrorBoletas($"No fue posible generar la boleta del ROE Id: {idRoe}. {detalle}".Trim());
                    }

                    pdfs.Add(archivo.FileContents);
                }

                return new ErrorDto<byte[]>
                {
                    Code = 0,
                    Result = MProGrXAuxiliarDB.CombinarBytesPdfSharp(pdfs.ToArray())
                };
            }
            catch (Exception ex)
            {
                return ErrorBoletas(ex.Message);
            }
        }

        private static ErrorDto<byte[]> ErrorBoletas(string descripcion) =>
            new() { Code = -1, Description = descripcion };

        private static FrmReporteGlobal CrearReporteBoleta(int codEmpresa, int idRoe, CajasRoeBoletasLoteRequest request)
        {
            var parametros = new
            {
                Fecha = request.Fecha,
                Usuario = $"Usuario : {request.Usuario.ToUpperInvariant()}",
                Empresa = request.Empresa,
                SubTitulo = $"ROE ID: {idRoe}",
                filtros = $" WHERE vCajas_ROE.ID_ROE = '{idRoe}'"
            };

            return new FrmReporteGlobal
            {
                codEmpresa = codEmpresa,
                parametros = JsonConvert.SerializeObject(parametros),
                nombreReporte = ReporteBoleta,
                usuario = request.Usuario,
                cod_reporte = "P",
                folder = "Cajas"
            };
        }

        /// <summary>
        /// Consulta los registros de CAJAS_ROE según los filtros enviados.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa.</param>
        /// <param name="param">Parámetros de filtro para la consulta.</param>
        /// <returns>Lista de registros de CAJAS_ROE que cumplen con los filtros.</returns>
        public ErrorDto<List<CajasRoeConsultaResult>> CajasRoe_Consulta(int codEmpresa, CajasRoeConsultaParams param)
        {
            return DbHelper.WithConn(_portalDb, codEmpresa, conn =>
            {
                var sql = new StringBuilder(@"
                    SELECT 
                        ID_ROE AS Id_Roe,
                        TIPOROE AS TipoRoe,
                        RTRIM(CEDULA_ASO) AS Cedula_Aso,
                        IDENTIFICACION_DEPO AS Identificacion_Depo,
                        NOMBRE_DEPO AS Nombre_Depo,
                        FECHA AS Fecha,
                        USUARIO AS Usuario,
                        MONTO_LOCAL AS Monto_Local,
                        MONTO_DOL AS Monto_Dol,
                        TIPO_CAMBIO AS Tipo_Cambio,
                        REGISTRO_FECHA AS Registro_Fecha,
                        REGISTRO_USUARIO AS Registro_Usuario,
                        ACTUALIZA_FECHA AS Actualiza_Fecha,
                        ACTUALIZA_USUARIO AS Actualiza_Usuario,
                        USUARIO_ANULACION AS Usuario_Anulacion,
                        FECHA_ANULACION AS Fecha_Anulacion,
                        OBSERV_ANULACION AS Observ_Anulacion,
                        IMPRIME_FECHA AS Imprime_Fecha,
                        IMPRIME_USUARIO AS Imprime_Usuario,
                        ISNULL(ID_SESION,'') AS Id_Sesion,
                        ESTADO AS Estado
                    FROM CAJAS_ROE
                    WHERE 1=1
                ");
                var parameters = new DynamicParameters();

                AppendFechaFiltro(sql, parameters, param);
                AppendSesionFiltro(sql, parameters, param);
                AppendCedulaIdentificacionFiltro(sql, parameters, param);
                AppendNombreDepoFiltro(sql, parameters, param);
                AppendEstadoFiltro(sql, param.EstadoFiltro);

                sql.Append(" ORDER BY FECHA DESC");

                var response = conn.Query<CajasRoeConsultaResult>(sql.ToString(), parameters).ToList();
                return response;
            });
        }

        /// <summary>
        /// Valida si un ROE puede ser impreso según la función fxCajas_ROE_Imprime_Valida.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa.</param>
        /// <param name="idRoe">ID del ROE a validar.</param>
        /// <returns>Resultado de validación (1: puede imprimir, 0: no puede).</returns>
        public ErrorDto<CajasRoeImprimeValidaResult?> CajasRoe_Imprime_Valida(int codEmpresa, int idRoe)
        {
            var query = "SELECT dbo.fxCajas_ROE_Imprime_Valida(@IdRoe) AS Imprime";
            var param = new { IdRoe = idRoe };
            return DbHelper.WithConn(_portalDb, codEmpresa, conn =>
                conn.QueryFirstOrDefault<CajasRoeImprimeValidaResult>(query, param)
            );
        }

        /// <summary>
        /// Ejecuta el procedimiento spCajas_ROE_Imprime para registrar la impresión de un ROE.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa.</param>
        /// <param name="param">Parámetros con el ID del ROE y el usuario.</param>
        /// <returns>Resultado de la operación (Pass y Mensaje).</returns>
        public ErrorDto<CajasRoeImprimeResult?> CajasRoe_Imprime(int codEmpresa, CajasRoeImprimeParams param)
        {
            return DbHelper.WithConn(_portalDb, codEmpresa, conn =>
            {
                var dbParam = new { ROE = param.Roe, param.Usuario };
                return conn.QueryFirstOrDefault<CajasRoeImprimeResult>(
                    "spCajas_ROE_Imprime",
                    dbParam,
                    commandType: CommandType.StoredProcedure
                );
            });
        }

        // Métodos auxiliares privados para filtros (sin cambios)
        private static void AppendFechaFiltro(StringBuilder sql, DynamicParameters parameters, CajasRoeConsultaParams param)
        {
            if (param.FechaDesde.HasValue && param.FechaHasta.HasValue)
            {
                sql.Append(" AND FECHA BETWEEN @FechaDesde AND @FechaHasta");
                parameters.Add("FechaDesde", param.FechaDesde.Value.Date);
                parameters.Add("FechaHasta", param.FechaHasta.Value.Date.AddHours(23).AddMinutes(59).AddSeconds(59));
            }
        }

        private static void AppendSesionFiltro(StringBuilder sql, DynamicParameters parameters, CajasRoeConsultaParams param)
        {
            if (param.IdSesion.HasValue)
            {
                sql.Append(" AND ID_SESION = @IdSesion");
                parameters.Add("IdSesion", param.IdSesion.Value);
            }
        }

        private static void AppendCedulaIdentificacionFiltro(StringBuilder sql, DynamicParameters parameters, CajasRoeConsultaParams param)
        {
            var conds = new List<string>();
            if (!string.IsNullOrWhiteSpace(param.CedulaAso))
            {
                conds.Add("CEDULA_ASO LIKE @CedulaAso");
                parameters.Add("CedulaAso", $"%{param.CedulaAso}%");
            }
            if (!string.IsNullOrWhiteSpace(param.IdentificacionDepo))
            {
                conds.Add("IDENTIFICACION_DEPO LIKE @IdentificacionDepo");
                parameters.Add("IdentificacionDepo", $"%{param.IdentificacionDepo}%");
            }
            if (conds.Count > 0)
            {
                sql.Append(" AND (");
                sql.Append(string.Join(" OR ", conds));
                sql.Append(')');
            }
        }

        private static void AppendNombreDepoFiltro(StringBuilder sql, DynamicParameters parameters, CajasRoeConsultaParams param)
        {
            if (!string.IsNullOrWhiteSpace(param.NombreDepo))
            {
                sql.Append(" AND (NOMBRE_DEPO LIKE @NombreDepo)");
                parameters.Add("NombreDepo", $"%{param.NombreDepo}%");
            }
        }

        private static void AppendEstadoFiltro(StringBuilder sql, string? estadoFiltro)
        {
            switch (estadoFiltro)
            {
                case "Activo":
                    sql.Append(" AND ESTADO = 'A'");
                    break;
                case "Inactivo":
                    sql.Append(" AND ESTADO = 'I'");
                    break;
                case "PendienteActu":
                    sql.Append(" AND ESTADO = 'A' AND REGISTRO_FECHA IS NOT NULL AND ACTUALIZA_FECHA IS NULL");
                    break;
                case "PendienteImprimir":
                    sql.Append(" AND ESTADO = 'A' AND REGISTRO_FECHA IS NOT NULL AND IMPRIME_FECHA IS NULL");
                    break;
            }
        }
    }
}
