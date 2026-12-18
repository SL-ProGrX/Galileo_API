using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX.Cajas;
using Microsoft.Data.SqlClient;
using System.Text;
using System.Xml.Linq;

namespace Galileo_API.DataBaseTier.ProGrX.Cajas
{
    public class FrmCajasCargaSaldosFavorDB
    {
        private readonly PortalDB _portalDb;

        public FrmCajasCargaSaldosFavorDB(IConfiguration config)
        {
            _portalDb = new PortalDB(config);
        }

        /// <summary>
        /// Obtiene los tipos de saldo a favor activos.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa.</param>
        /// <returns></returns>
        public ErrorDto<List<DropDownListaGenericaModel>> CargaSaldosFavor_Tipos_Obtener(int codEmpresa)
        {
            var query = @"SELECT rtrim(DOC_TIPO) AS item, rtrim(DESCRIPCION) AS descripcion 
                          FROM CAJAS_SALDOS_FAVOR_TIPOS 
                          WHERE ACTIVO = 1 
                          ORDER BY DOC_TIPO";
            return DbHelper.ExecuteListQuery<DropDownListaGenericaModel>(_portalDb, codEmpresa, query);
        }

        /// <summary>
        /// Obtiene únicamente cédula y nombre para la búsqueda de socios de Cajas: Saldos a Favor.
        /// </summary>
        public ErrorDto<CajasCargaSaldosFavorSociosLista> CargaSaldosFavor_Socios_Obtener(
            int codEmpresa,
            string? filtro,
            int pagina,
            int paginacion,
            bool exacto)
        {
            const string where = @"
WHERE (@Exacto = 1 AND Cedula = @Filtro)
   OR (@Exacto = 0 AND (
       @Filtro = ''
       OR Cedula LIKE '%' + @Filtro + '%'
       OR Nombre LIKE '%' + @Filtro + '%'))";

            var filtroNormalizado = filtro?.Trim() ?? string.Empty;
            var paginaNormalizada = Math.Max(0, pagina);
            var paginacionNormalizada = Math.Clamp(paginacion, 1, 30);

            return DbHelper.WithConn(_portalDb, codEmpresa, conn =>
            {
                var parametros = new
                {
                    Filtro = filtroNormalizado,
                    Exacto = exacto
                };

                var total = conn.ExecuteScalar<int>(
                    $"SELECT COUNT(1) FROM Socios {where}",
                    parametros);

                var lista = conn.Query<CajasCargaSaldosFavorSocio>(
                    $@"
SELECT Cedula, Nombre
FROM Socios
{where}
ORDER BY Cedula
OFFSET @Pagina ROWS FETCH NEXT @Paginacion ROWS ONLY;",
                    new
                    {
                        Filtro = filtroNormalizado,
                        Exacto = exacto,
                        Pagina = exacto ? 0 : paginaNormalizada,
                        Paginacion = exacto ? 1 : paginacionNormalizada
                    })
                    .ToList();

                return new CajasCargaSaldosFavorSociosLista
                {
                    Total = total,
                    Lista = lista
                };
            });
        }

        /// <summary>
        /// Obtiene los conceptos de retención activos para Carga de Saldos a Favor.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa.</param>
        /// <returns>Conceptos de retención activos ordenados por descripción.</returns>
        public ErrorDto<List<DropDownListaGenericaModel>> Cajas_CargaSaldosFavor_Retenciones_Obtener(int codEmpresa)
        {
            const string query = @"
                SELECT 
                          RTRIM(C.cod_servicio)     AS item,
                          CONCAT(RTRIM(C.descripcion), ' | ', RTRIM(C.cod_recaudador), ' | ', C.COD_CUENTA ) AS descripcion      
                    FROM dbo.CAJAS_SERVICIOS C WHERE C.ACTIVO = 1
                    ORDER BY C.cod_recaudador ASC";

            return DbHelper.ExecuteListQuery<DropDownListaGenericaModel>(
                _portalDb,
                codEmpresa,
                query);
        }

        /// <summary>
        /// Envía al proceso de retención los depósitos seleccionados.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa.</param>
        /// <param name="request">Depósitos, código de retención y usuario.</param>
        /// <returns>Cantidad de depósitos recibidos por el procedimiento.</returns>
        public ErrorDto<int> Cajas_CargaSaldosFavor_Retencion_Aplicar(
            int codEmpresa,
            CajasCargaSaldosFavorRetencionRequest request)
        {
            if (request.DepositoIds is not { Count: > 0 } ||
                request.DepositoIds.Any(id => id <= 0))
            {
                return DbHelper.CreateErrorResponse<int>(
                    "Debe enviar al menos un depósito válido.");
            }

            if (string.IsNullOrWhiteSpace(request.RetencionCodigo) ||
                request.RetencionCodigo.Equals(
                    "X",
                    StringComparison.OrdinalIgnoreCase))
            {
                return DbHelper.CreateErrorResponse<int>(
                    "El código de retención es requerido.");
            }

            if (string.IsNullOrWhiteSpace(request.Usuario))
            {
                return DbHelper.CreateErrorResponse<int>(
                    "El usuario es requerido.");
            }

            var depositosXml = ConstruirDepositosRetencionXml(
                request.DepositoIds);

            return DbHelper.WithConn(_portalDb, codEmpresa, conn =>
                conn.QuerySingle<int>(
                    "spCajas_W_CargaSaldosFavor_Retencion_Aplicar",
                    new
                    {
                        DepositosXml = depositosXml,
                        RetencionCodigo = request.RetencionCodigo.Trim(),
                        Usuario = request.Usuario.Trim(),
                        Contabilidad = request.codContabilidad
                    },
                    commandType: System.Data.CommandType.StoredProcedure));
        }

        /// <summary>
        /// Construye el XML de depósitos utilizado por el proceso de retención.
        /// </summary>
        private static string ConstruirDepositosRetencionXml(
            IEnumerable<long> depositoIds)
        {
            var documento = new XElement(
                "depositos",
                depositoIds
                    .Distinct()
                    .Select(id =>
                        new XElement(
                            "deposito",
                            new XAttribute("id", id))));

            return documento.ToString(SaveOptions.DisableFormatting);
        }

        /// <summary>
        /// Obtiene las entidades pagadoras activas ordenadas por código o descripción.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa.</param>
        /// <param name="ordenPorDescripcion">Si es true, ordena por descripción; si es false, por código.</param>
        /// <returns></returns>
        public ErrorDto<List<DropDownListaGenericaModel>> CargaSaldosFavor_EntidadesPagadoras_Obtener(int codEmpresa, bool ordenPorDescripcion)
        {
            var orderBy = ordenPorDescripcion ? "DESCRIPCION" : "COD_ENTIDAD_PAGO";
            var query = $@"SELECT COD_ENTIDAD_PAGO AS item, DESCRIPCION AS descripcion 
                           FROM SIF_ENTIDADES_PAGO 
                           WHERE ACTIVA = 1 
                           ORDER BY {orderBy}";
            return DbHelper.ExecuteListQuery<DropDownListaGenericaModel>(_portalDb, codEmpresa, query);
        }

        /// <summary>
        /// Obtiene los orígenes de recursos activos ordenados por código o descripción.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa.</param>
        /// <param name="ordenPorDescripcion">Si es true, ordena por descripción; si es false, por código.</param>
        /// <returns></returns>
        public ErrorDto<List<DropDownListaGenericaModel>> CargaSaldosFavor_OrigenRecursos_Obtener(int codEmpresa, bool ordenPorDescripcion)
        {
            var orderBy = ordenPorDescripcion ? "DESCRIPCION" : "COD_ORIGEN_RECURSOS";
            var query = $@"SELECT COD_ORIGEN_RECURSOS AS item, DESCRIPCION AS descripcion 
                           FROM SIF_ORIGEN_RECURSOS 
                           WHERE ACTIVA = 1 
                           ORDER BY {orderBy}";
            return DbHelper.ExecuteListQuery<DropDownListaGenericaModel>(_portalDb, codEmpresa, query);
        }

        /// <summary>
        /// Obtiene la lista de tipos de liquidación autorizadas por usuario y tipo de documento.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa.</param>
        /// <param name="param">Parámetros: Usuario, TipoDoc.</param>
        /// <returns></returns>
        public ErrorDto<List<CajasSaldoFavorTipoLiquidacionResult>> CargaSaldosFavor_TipoLiquidacion_Obtener(int codEmpresa, CajasSaldoFavorTipoLiquidacionParams param)
        {
            return DbHelper.WithConn(_portalDb, codEmpresa, conn =>
            {
                var parameters = new { param.Usuario, param.TipoDoc };
                return conn.Query<CajasSaldoFavorTipoLiquidacionResult>(
                    "spCajas_SaldoFavorTipoLiquidacion",
                    parameters,
                    commandType: System.Data.CommandType.StoredProcedure
                ).ToList();
            });
        }

        /// <summary>
        /// Consulta la vista de saldos a favor con filtros dinámicos.
        /// </summary>
        /// <param name="param">Parámetros de filtro.</param>
        /// <returns></returns>
        public ErrorDto<List<CajasSaldosFavorConsultaResult>> CargaSaldosFavor_Consulta(CajasSaldosFavorConsultaParams param)
        {
            return DbHelper.WithConn(_portalDb, param.CodEmpresa ?? 0, conn =>
            {
                // Seguridad: whereClause solo contiene condiciones con nombres de columna fijos y todos los valores del usuario se pasan como parámetros.
                var (whereClause, parameters) = BuildSaldosFavorWhere(param);
                var sqlBuilder = new StringBuilder("SELECT * FROM vCajas_Saldos_Favor WHERE 1=1");
                sqlBuilder.Append(whereClause);
                sqlBuilder.Append(" ORDER BY REGISTRO_FECHA DESC");
                var sql = sqlBuilder.ToString();
                var resultado = conn.Query<CajasSaldosFavorConsultaResult>(sql, parameters).ToList();

                // Los saldos retenidos no tienen Nombre real (la vista lo trae NULL); se muestra "Retenido".
                if (param.SoloRetenidos == true)
                {
                    foreach (var fila in resultado)
                        fila.Nombre = "Retenido";
                }

                return resultado;
            });
        }

        private static (string whereClause, DynamicParameters parameters) BuildSaldosFavorWhere(CajasSaldosFavorConsultaParams param)
        {
            var where = new StringBuilder();
            var parameters = new DynamicParameters();

            // Saldos Retenidos: registros sin Nombre (no identificados a un socio) y Saldo = 0.
            // Reemplaza el filtro normal de saldo/nombre; las demás condiciones (fechas, tipo doc,
            // entidad pagadora, origen de recursos, monto) se siguen aplicando si vienen informadas.
            if (param.SoloRetenidos == true)
            {
                where.Append(" AND NOTAS = 'Retenido'");
            }
            else
            {
                // Comportamiento normal: nunca se muestran los saldos retenidos (sin nombre).
                where.Append(" AND Nombre IS NOT NULL");

                if (param.SaldoMayorCero.HasValue)
                    where.Append(param.SaldoMayorCero.Value ? " AND Saldo > 0" : " AND Saldo <= 0");

                AddLike(where, parameters, param.Cedula, "Cedula");
                AddLike(where, parameters, param.Nombre, "Nombre", "ISNULL(Nombre,'')");
            }

            if (param.FiltrarFechas == true && param.FechaDesde.HasValue && param.FechaHasta.HasValue)
            {
                where.Append(" AND registro_fecha BETWEEN @FechaDesde AND @FechaHasta");
                parameters.Add("FechaDesde", param.FechaDesde.Value.Date);
                parameters.Add("FechaHasta", param.FechaHasta.Value.Date.AddHours(23).AddMinutes(59).AddSeconds(59));
            }

            if(param.DocTipo != "TODOS")
            {
                AddEquals(where, parameters, param.DocTipo, "Doc_Tipo");
            }
            
            AddLike(where, parameters, param.DocNumero, "DocNumero", "Doc_Numero");
            AddLike(where, parameters, param.Usuario, "Usuario", "Registro_Usuario");
            if (param.CodEntidadPago  != "TODOS")
            {
                AddEquals(where, parameters, param.CodEntidadPago, "COD_ENTIDAD_PAGO");
            }

            if (param.CodOrigenRecursos  != "TODOS")
            {
                AddEquals(where, parameters, param.CodOrigenRecursos, "COD_ORIGEN_RECURSOS");
            }


           
            

            if (param.SoloConOrigenRecursos == true)
                where.Append(" AND COD_ORIGEN_RECURSOS IS NOT NULL");

            if (param.MontoInicio.HasValue && param.MontoFin.HasValue)
            {
                where.Append(" AND Monto BETWEEN @MontoInicio AND @MontoFin");
                parameters.Add("MontoInicio", param.MontoInicio.Value);
                parameters.Add("MontoFin", param.MontoFin.Value);
            }

            return (where.ToString(), parameters);
        }

        private static void AddLike(StringBuilder where, DynamicParameters parameters, string? value, string paramName, string? columnName = null)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                columnName ??= paramName;
                where.Append($" AND {columnName} LIKE @{paramName}");
                parameters.Add(paramName, $"%{value}%");
            }
        }

        private static void AddEquals(StringBuilder where, DynamicParameters parameters, string? value, string columnName)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                where.Append($" AND {columnName} = @{columnName}");
                parameters.Add(columnName, value);
            }
        }

        /// <summary>
        /// Obtiene la lista de cuentas bancarias autorizadas para depósitos directos en cajas.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa.</param>
        /// <param name="param">Parámetros: FormaPago.</param>
        /// <returns></returns>
        public ErrorDto<List<CajasDepositosCuentaBancariaAutResult>> CargaSaldosFavor_CuentasBancariasAut_Obtener(int codEmpresa, CajasDepositosCuentaBancariaAutParams param)
        {
            return DbHelper.WithConn(_portalDb, codEmpresa, conn =>
            {
                var parameters = new { param.FormaPago };
                return conn.Query<CajasDepositosCuentaBancariaAutResult>(
                    "spCajas_DepositosCuentasBancariasAut",
                    parameters,
                    commandType: System.Data.CommandType.StoredProcedure
                ).ToList();
            });
        }

        /// <summary>
        /// Consulta depósitos no identificados en vTes_Depositos_Tramite_Identifica con filtros dinámicos.
        /// </summary>
        /// <param name="param">Parámetros de filtro.</param>
        /// <returns></returns>
        public ErrorDto<List<CajasDepositosTramiteIdentificaResult>> Cajas_DepositosTramiteIdentifica_Consulta(CajasDepositosTramiteIdentificaParams param)
        {
            return DbHelper.WithConn(_portalDb, param.CodEmpresa ?? 0, conn =>
            {
                var sql = @"SELECT * FROM vTes_Depositos_Tramite_Identifica WHERE ID_REQUERIDA = 1 AND IDENTIFICADO = 0";
                var parameters = new DynamicParameters();

                if (param.FechaDesde.HasValue && param.FechaHasta.HasValue)
                {
                    sql += " AND Fecha BETWEEN @FechaDesde AND @FechaHasta";
                    parameters.Add("FechaDesde", param.FechaDesde.Value.Date);
                    parameters.Add("FechaHasta", param.FechaHasta.Value.Date.AddHours(23).AddMinutes(59).AddSeconds(59));
                }

                if (!string.IsNullOrWhiteSpace(param.Documento))
                {
                    sql += " AND Documento LIKE @Documento";
                    parameters.Add("Documento", $"%{param.Documento}%");
                }

                if (!string.IsNullOrWhiteSpace(param.CedulaOrigen))
                {
                    sql += " AND Cedula_Origen LIKE @CedulaOrigen";
                    parameters.Add("CedulaOrigen", $"%{param.CedulaOrigen}%");
                }

                if (param.IdBanco.HasValue)
                {
                    sql += " AND Id_Banco = @IdBanco";
                    parameters.Add("IdBanco", param.IdBanco.Value);
                }

                if (param.MontoInicio.HasValue && param.MontoFin.HasValue)
                {
                    sql += " AND Monto BETWEEN @MontoInicio AND @MontoFin";
                    parameters.Add("MontoInicio", param.MontoInicio.Value);
                    parameters.Add("MontoFin", param.MontoFin.Value);
                }

                sql += " ORDER BY Fecha DESC";

                return conn.Query<CajasDepositosTramiteIdentificaResult>(sql, parameters).ToList();
            });
        }

        /// <summary>
        /// Obtiene las formas de pago activas para dropdown.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa.</param>
        /// <returns></returns>
        public ErrorDto<List<DropDownListaGenericaModel>> CargaSaldosFavor_FormasPago_Obtener(int codEmpresa)
        {
            var query = @"SELECT rtrim(COD_FORMA_PAGO) AS item, rtrim(DESCRIPCION) AS descripcion
                          FROM SIF_FORMAS_PAGO
                          WHERE ACTIVA = 1
                            AND TIPO IN ('B','T')
                          ORDER BY COD_FORMA_PAGO";
            return DbHelper.ExecuteListQuery<DropDownListaGenericaModel>(_portalDb, codEmpresa, query);
        }

        /// <summary>
        /// Obtiene el tipo de una forma de pago según el código.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa.</param>
        /// <param name="codFormaPago">Código de la forma de pago.</param>
        /// <returns></returns>
        public ErrorDto<CajasFormasPagoTipoResult?> CargaSaldosFavor_FormaPagoTipo_Obtener(int codEmpresa, string codFormaPago)
        {
            return DbHelper.WithConn(_portalDb, codEmpresa, conn =>
            {
                var query = @"SELECT Tipo FROM sif_formas_pago WHERE COD_FORMA_PAGO = @codFormaPago";
                return conn.QueryFirstOrDefault<CajasFormasPagoTipoResult>(query, new { codFormaPago });
            });
        }

        /// <summary>
        /// Ejecuta la función fxTes_DP_Cargado para verificar si el depósito está cargado.
        /// </summary>
        /// <param name="param">Parámetros: CodEmpresa, IdBanco, Documento, Monto.</param>
        /// <returns></returns>
        public ErrorDto<CajasDepositosCargadoResult?> Cajas_DepositosCargado_Existe(CajasDepositosCargadoParams param)
        {
            return DbHelper.WithConn(_portalDb, param.CodEmpresa ?? 0, conn =>
            {
                var query = @"SELECT dbo.fxTes_DP_Cargado(@IdBanco, @Documento, '', @Monto) AS Existe";
                return conn.QueryFirstOrDefault<CajasDepositosCargadoResult>(query, new
                {
                    param.IdBanco,
                    param.Documento,
                    param.Monto
                });
            });
        }

        /// <summary>
        /// Inserta un registro en TES_DEPOSITOS_TRAMITE.
        /// </summary>
        /// <param name="param">Parámetros para el registro.</param>
        /// <returns></returns>
        public ErrorDto<bool> Cajas_DepositosTramite_Insertar(CajasDepositosTramiteInsertParams param)
        {
            return DbHelper.WithConn(_portalDb, param.CodEmpresa ?? 0, conn =>
            {
                var query = @"
                    INSERT TES_DEPOSITOS_TRAMITE(
                        id_Banco, documento, nsolicitud, fecha, monto, descripcion,
                        registro_fecha, registro_usuario, id_requerida, identificado, cod_cuenta
                    )
                    VALUES(
                        @IdBanco, @Documento, 0, @Fecha, @Monto, @Descripcion,
                        dbo.MyGetdate(), @Usuario, @IdRequerida, 0, @CodCuenta
                    )";
                conn.Execute(query, new
                {
                    param.IdBanco,
                    param.Documento,
                    param.Fecha,
                    param.Monto,
                    param.Descripcion,
                    param.Usuario,
                    param.IdRequerida,
                    param.CodCuenta
                });
                return true;
            });
        }

        /// <summary>
        /// Ejecuta el procedimiento spCajas_Identifica_TES_Depositos.
        /// </summary>
        /// <param name="param">Parámetros para la identificación.</param>
        /// <returns></returns>
        public ErrorDto<bool> Cajas_IdentificaTesDepositos(CajasIdentificaTesDepositosParams param)
        {
            return DbHelper.WithConn(_portalDb, param.CodEmpresa ?? 0, conn =>
            {
                var parameters = new
                {
                    param.IdBanco,
                    param.Documento,
                    param.Cedula,
                    param.Nombre,
                    param.Usuario
                };
                conn.Execute("spCajas_Identifica_TES_Depositos", parameters, commandType: System.Data.CommandType.StoredProcedure);
                return true;
            });
        }

        /// <summary>
        /// Inserta un registro en TES_DEPOSITOS_TRAMITE_INCONSISTENCIAS.
        /// </summary>
        /// <param name="param">Parámetros para el registro.</param>
        /// <returns></returns>
        public ErrorDto<bool> Cajas_DepositosTramiteInconsistencia_Insertar(CajasDepositosTramiteInconsistenciaInsertParams param)
        {
            return DbHelper.WithConn(_portalDb, param.CodEmpresa ?? 0, conn =>
            {
                var query = @"
                    INSERT TES_DEPOSITOS_TRAMITE_INCONSISTENCIAS(
                        id_Banco, documento, fecha, monto, descripcion,
                        registro_fecha, registro_usuario, inconsistencia
                    )
                    VALUES(
                        @IdBanco, @Documento, @Fecha, @Monto, @Descripcion,
                        dbo.MyGetdate(), @Usuario, @Inconsistencia
                    )";
                conn.Execute(query, new
                {
                    param.IdBanco,
                    param.Documento,
                    param.Fecha,
                    param.Monto,
                    param.Descripcion,
                    param.Usuario,
                    param.Inconsistencia
                });
                return true;
            });
        }

        /// <summary>
        /// Ejecuta el procedimiento spCajas_SaldoFavorCarga.
        /// </summary>
        /// <param name="param">Parámetros: CodEmpresa, CodFormaPago,Documento, Cedula, Nombre, Usuario.</param>
        /// <returns></returns>
        public ErrorDto<bool> Cajas_SaldoFavorCarga(CajasSaldoFavorCargaParams param)
        {
            return DbHelper.WithConn(_portalDb, param.CodEmpresa ?? 0, conn =>
            {
                var parameters = new
                {
                    param.CodFormaPago,
                    param.Documento,
                    param.Cedula,
                    param.Nombre,
                    param.Usuario
                };
                conn.Execute("spCajas_SaldoFavorCarga", parameters, commandType: System.Data.CommandType.StoredProcedure);
                return true;
            });
        }

        /// <summary>
        /// Ejecuta el procedimiento spCajas_Identifica_TES_Depositos con todos los parámetros.
        /// </summary>
        /// <param name="param">Parámetros: CodEmpresa, IdBanco, Documento, Cedula, Nombre, Usuario, CodEntidadPago, CodOrigenRecursos, DepositoId.</param>
        /// <returns></returns>
        public ErrorDto<bool> Cajas_IdentificaTesDepositos_Full(CajasIdentificaTesDepositosFullParams param)
        {
            var resp = new ErrorDto<bool> { Result = true };

            try
            {
                return DbHelper.WithConn(_portalDb, param.CodEmpresa ?? 0, conn =>
                {
                    var parameters = new
                    {
                        Banco = param.IdBanco,
                        Documento = param.Documento,
                        Cedula = param.Cedula,
                        Nombre = param.Nombre,
                        Usuario = param.Usuario,
                        CodPagador = param.CodEntidadPago,
                        CodOrigenRecuros = param.CodOrigenRecursos,
                        TramiteId = param.DepositoId
                    };
                    conn.Execute("spCajas_Identifica_TES_Depositos", parameters, commandType: System.Data.CommandType.StoredProcedure);
                    return true;
                });
            }
            catch (Exception ex)
            {
                resp.Code = -1;
                resp.Description = ex.Message;
                resp.Result = false;
                return resp;
            }
        }

        /// <summary>
        /// Ejecuta el procedimiento spCajasNotificaDepositos con IdSaldoFavor.
        /// </summary>
        /// <param name="param">Parámetros: CodEmpresa, IdSaldoFavor.</param>
        /// <returns></returns>
        public ErrorDto<bool> Cajas_NotificaDepositos(CajasNotificaDepositosParams param)
        {
            return DbHelper.WithConn(_portalDb, param.CodEmpresa ?? 0, conn =>
            {
                var parameters = new
                {
                    Banco = (short?)null,
                    Documento = (string?)null,
                    CodSaldoFavor = param.IdSaldoFavor
                };
                conn.Execute("spCajasNotificaDepositos", parameters, commandType: System.Data.CommandType.StoredProcedure);
                return true;
            });
        }

        /// <summary>
        /// Impide liquidar dos veces un mismo saldo a favor: bloquea el registro, valida que
        /// conserve saldo y ejecuta la liquidación en la misma transacción. Los SP no lo validan.
        /// </summary>
        private static T EjecutarConSaldoBloqueado<T>(
            SqlConnection conn,
            int? idSaldoFavor,
            Func<SqlTransaction, T> liquidar)
        {
            const string sql = @"
                SELECT SALDO
                FROM CAJAS_SALDO_FAVOR WITH (UPDLOCK)
                WHERE LINEA = @IdSaldoFavor;";

            conn.Open();
            using var transaction = conn.BeginTransaction();

            var saldo = conn.QueryFirstOrDefault<decimal?>(sql, new { IdSaldoFavor = idSaldoFavor }, transaction);
            if (saldo is null || saldo <= 0)
            {
                throw new InvalidOperationException(
                    $"El saldo a favor Id {idSaldoFavor} no tiene saldo disponible para liquidar.");
            }

            var resultado = liquidar(transaction);
            transaction.Commit();
            return resultado;
        }

        /// <summary>
        /// Ejecuta el SP de liquidación de saldo a favor según el método indicado.
        /// </summary>
        /// <param name="param">Parámetros: CodEmpresa, Metodo, Linea, Usuario.</param>
        /// <returns></returns>
        public ErrorDto<bool> Cajas_SaldoFavorLiquidacion(CajasSaldoFavorLiquidacionParams param)
        {
            var resp = new ErrorDto<bool> { Result = true };

            if (string.IsNullOrWhiteSpace(param.Metodo))
            {
                resp.Code = -1;
                resp.Description = "El método de liquidación es requerido.";
                resp.Result = false;
                return resp;
            }

            string spName = param.Metodo.Trim().ToUpper() switch
            {
                "T" => "spCajas_SaldoFavorLiquidacionTesoreria",
                "F" => "spCajas_SaldoFavorLiquidacionFondos",
                "E" => "spCajas_SaldoFavorLiquidacionExclusion",
                "C" => "spCajas_SaldoFavorLiquidacionRC_Efectivo",
                _ => string.Empty
            };

            if (string.IsNullOrEmpty(spName))
            {
                resp.Code = -1;
                resp.Description = $"Método de liquidación no válido: '{param.Metodo}'. Valores permitidos: T, F, E, C.";
                resp.Result = false;
                return resp;
            }

            try
            {
                return DbHelper.WithConn(_portalDb, param.CodEmpresa ?? 0, conn =>
                {
                    var parameters = new
                    {
                        IdSaldoFavor = param.Linea,
                        Usuario = param.Usuario
                    };

                    return EjecutarConSaldoBloqueado(conn, param.Linea, transaction =>
                    {
                        conn.Execute(spName, parameters, transaction, commandType: System.Data.CommandType.StoredProcedure);
                        return true;
                    });
                });
            }
            catch (Exception ex)
            {
                resp.Code = -1;
                resp.Description = ex.Message;
                resp.Result = false;
                return resp;
            }
        }


        /// <summary>
        /// Obtiene los tipos de saldo a favor disponibles para liquidar de un cliente.
        /// Equivalente a spCajas_SF_Liquidables (consulta de tipos) del VB6.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="cedula">Cédula del cliente.</param>
        /// <returns>Lista de tipos de documento con saldo positivo.</returns>
        public ErrorDto<List<CajasTransacSFLiqTipoSaldoResult>> Cajas_TransacSFLiq_TiposSaldo_Obtener(
            int codEmpresa,
            string cedula)
        {
            const string sql = @"
                SELECT
                    RTRIM(T.DOC_TIPO) AS item,
                    RTRIM(T.DESCRIPCION) AS descripcion
                FROM CAJAS_SALDO_FAVOR C
                INNER JOIN CAJAS_SALDOS_FAVOR_TIPOS T ON C.DOC_TIPO = T.DOC_TIPO
                WHERE C.SALDO > 0
                  AND C.CEDULA = @Cedula
                GROUP BY T.DOC_TIPO, T.DESCRIPCION
                ORDER BY T.DOC_TIPO;";

            return DbHelper.WithConn(_portalDb, codEmpresa, conn =>
            {
                var result = conn.Query<CajasTransacSFLiqTipoSaldoResult>(
                    sql,
                    new { Cedula = cedula })
                    .ToList();

                return result;
            });
        }

        /// <summary>
        /// Ejecuta la liquidación de un saldo a favor y retorna el documento generado.
        /// Equivalente a spCajas_SaldoFavorLiquidacion* del VB6, con retorno de NumDoc/TipoDoc.
        /// </summary>
        /// <param name="param">Parámetros de liquidación.</param>
        /// <returns>NumDoc y TipoDoc generados (para impresión de recibo en efectivo).</returns>
        public ErrorDto<CajasTransacSFLiqLiquidarResult> Cajas_TransacSFLiq_Liquidar(
            CajasTransacSFLiqLiquidarParams param)
        {
            return DbHelper.WithConn(_portalDb, param.CodEmpresa ?? 0, conn =>
            {
                string spName = param.Metodo switch
                {
                    "T" => "spCajas_SaldoFavorLiquidacionTesoreria",
                    "F" => "spCajas_SaldoFavorLiquidacionFondos",
                    "E" => "spCajas_SaldoFavorLiquidacionRC_Efectivo",
                    _ => throw new ArgumentException("Método de liquidación no válido")
                };

                var spParams = new
                {
                    IdSaldoFavor = param.Linea,
                    Usuario = param.Usuario.Trim(),
                    Caja = param.Caja.Trim(),
                    Apertura = param.Apertura
                };

                var row = EjecutarConSaldoBloqueado(conn, param.Linea, transaction =>
                    conn.QueryFirstOrDefault<dynamic>(
                        spName,
                        spParams,
                        transaction,
                        commandType: System.Data.CommandType.StoredProcedure));

                var result = new CajasTransacSFLiqLiquidarResult
                {
                    NumDoc = row != null ? Convert.ToInt64(row.NumDoc ?? 0) : 0,
                    TipoDoc = row?.TipoDoc?.ToString() ?? string.Empty
                };

                return result;
            });
        }
    }
}
