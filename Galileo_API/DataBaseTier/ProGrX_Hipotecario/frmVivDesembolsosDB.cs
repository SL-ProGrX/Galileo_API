using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX.Cobros;
using Galileo_API.Models.ProGrX_Hipotecario;
using Microsoft.Data.SqlClient;
using System;
using System.Data;

namespace Galileo_API.DataBaseTier.ProGrX_Hipotecario
{
    public class FrmVivDesembolsosDb
    {
        private readonly PortalDB _portalDb;

        public FrmVivDesembolsosDb(IConfiguration config)
            : this(
                new PortalDB(config),
                new MSecurityMainDb(config))
        {
        }

        public FrmVivDesembolsosDb(PortalDB portalDB, MSecurityMainDb dbBitacora)
        {
            _portalDb = portalDB;
        }

        private ErrorDto<T> ExecuteQuery<T>(int codEmpresa, Func<SqlConnection, T> query)
        {
            var response = new ErrorDto<T>();

            try
            {
                using var cn = new SqlConnection(
                    _portalDb.ObtenerDbConnStringEmpresa(codEmpresa));

                response.Result = query(cn);
            }
            catch (Exception ex)
            {
                response.Code = -1;
                response.Description = ex.Message;
            }

            return response;
        }

        /// <summary>
        /// Operaciones listar
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <returns></returns>
        public ErrorDto<List<OperacionBusquedaDto>> Operaciones_Listar(int codEmpresa)
        {
            return ExecuteQuery(codEmpresa, cn =>
            {
                const string sql = @"
                    SELECT TOP 10
                        id_solicitud AS operacion,
                        RTRIM(codigo) AS codigo,
                        RTRIM(cedula) AS cedula,
                        montoapr,
                        saldo
                    FROM reg_creditos
                    WHERE estadosol = 'F'
                    ORDER BY id_solicitud";

                return cn.Query<OperacionBusquedaDto>(sql).ToList();
            });
        }

        /// <summary>
        /// Lista las operaciones disponibles para la consulta de desembolsos.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa.</param>
        /// <param name="request">Criterios opcionales de búsqueda.</param>
        /// <returns>Operaciones formalizadas con su último desembolso.</returns>
        public ErrorDto<List<ConsultaDesembolsoDto>> ConsultaDesembolso_Listar(
            int codEmpresa,
            ConsultaDesembolsoRequestDto request)
        {
            return ExecuteQuery(codEmpresa, cn =>
            {
                const string sql = @"
                    SELECT TOP (200)
                        R.ID_SOLICITUD AS operacion,
                        RTRIM(ISNULL(S.CEDULA, '')) AS cedula,
                        RTRIM(ISNULL(S.NOMBRE, '')) AS nombre,
                        RTRIM(ISNULL(R.CODIGO, '')) AS linea,
                        UltimoDesembolso.CodigoDesembolso AS desembolso,
                        ISNULL(UltimoDesembolso.Monto, 0) AS monto,
                        ISNULL(Disponible.Disponible, 0) AS disponible,
                        RTRIM(ISNULL(UltimoDesembolso.RegistroUsuario, '')) AS usuario
                    FROM REG_CREDITOS AS R
                    INNER JOIN SOCIOS AS S
                        ON R.CEDULA = S.CEDULA
                    INNER JOIN ViviendaDesembolsosDisponible AS Disponible
                        ON R.ID_SOLICITUD = Disponible.NumeroOperacion
                    OUTER APPLY
                    (
                        SELECT TOP (1)
                            D.CodigoDesembolso,
                            D.Monto,
                            D.RegistroUsuario
                        FROM ViviendaDesembolsos AS D
                        WHERE D.NumeroOperacion = R.ID_SOLICITUD
                        ORDER BY D.CodigoDesembolso DESC
                    ) AS UltimoDesembolso
                    WHERE R.ESTADOSOL = 'F'
                        AND R.EMITIR NOT IN ('CK', 'TE')
                        AND Disponible.Disponible > 0
                        AND (@operacion IS NULL OR R.ID_SOLICITUD = @operacion)
                        AND (@cedula = '' OR S.CEDULA LIKE '%' + @cedula + '%')
                        AND (@nombre = '' OR S.NOMBRE LIKE '%' + @nombre + '%')
                        AND (@linea = '' OR R.CODIGO = @linea)
                    ORDER BY R.ID_SOLICITUD DESC";

                return cn.Query<ConsultaDesembolsoDto>(sql, new
                {
                    request.operacion,
                    request.cedula,
                    request.nombre,
                    request.linea
                }).ToList();
            });
        }

        /// <summary>
        /// Lineas listar
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <returns></returns>
        public ErrorDto<List<DropDownListaGenericaModel>> Lineas_Listar(int codEmpresa)
        {
            return ExecuteQuery(codEmpresa, cn =>
            {
                const string sql = @"
                    SELECT
                        RTRIM(codigo) AS item,
                        RTRIM(ISNULL(DESCRIPCION_LINEA, DESCRIPCION)) AS descripcion
                    FROM catalogo
                    ORDER BY descripcion";

                return cn.Query<DropDownListaGenericaModel>(sql).ToList();
            });
        }

        /// <summary>
        /// Consulta de desembolsos
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="operacion"></param>
        /// <returns></returns>
        public ErrorDto<VivDesembolsoHeaderDto> Desembolso_Consultar(int codEmpresa, int operacion)
        {
            return ExecuteQuery(codEmpresa, cn => LeerCalculo(cn, operacion));
        }

        public static VivDesembolsoHeaderDto LeerCalculo(SqlConnection cn, int operacion, SqlTransaction? tx = null)
        {
            var calculo = cn.QueryFirstOrDefault<VivDesembolsoHeaderDto>(
                "EXEC dbo.spCRDViviendaDesembolsoCalculo @operacion", new { operacion }, tx);
            if (operacion <= 0 || calculo?.id_solicitud != operacion)
                throw new InvalidOperationException("No se encontró la operación para el cálculo del desembolso.");
            return calculo;
        }

        private static decimal ValidarDisponiblePendiente(
            SqlConnection cn, int? garantia, int? operacion, decimal? disponibleOriginal, decimal? disponible)
        {
            if (disponible is null or < 0)
                throw new InvalidOperationException("El monto disponible es inválido.");

            const string sql = @"
                SELECT G.NumeroOperacion
                FROM dbo.ViviendaGarantia G
                INNER JOIN dbo.REG_CREDITOS R ON R.ID_SOLICITUD = G.NumeroOperacion
                WHERE G.IdGarantia = @garantia AND R.ESTADO IN ('A', 'C')
                  AND (@operacion IS NULL OR G.NumeroOperacion = @operacion)";

            int numero = cn.QueryFirstOrDefault<int?>(sql, new { garantia, operacion })
                ?? throw new InvalidOperationException("Verifique la garantía y el estado del crédito antes de desembolsar.");

            var calculo = LeerCalculo(cn, numero);
            return ValidarSaldoOriginal(calculo, disponibleOriginal);
        }

        private static decimal ValidarSaldoOriginal(VivDesembolsoHeaderDto calculo, decimal? disponibleOriginal)
        {
            if (calculo.Bruto is not decimal bruto)
                throw new InvalidOperationException("La operación no tiene un disponible registrado.");
            // Los clientes anteriores no enviaban el saldo de la pantalla.
            if (disponibleOriginal.HasValue &&
                decimal.Round(bruto - (calculo.IntAcumulado ?? 0), 2) != decimal.Round(disponibleOriginal.Value, 2))
                throw new InvalidOperationException("El disponible cambió. Actualice la operación antes de continuar.");
            return bruto;
        }

        /// <summary>
        /// Desembolsos listar
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="operacion"></param>
        /// <returns></returns>
        public ErrorDto<List<VivDesembolsoDto>> Desembolsos_Listar(int codEmpresa, int operacion)
        {
            return ExecuteQuery(codEmpresa, cn =>
            {
                const string sql = @"
                    SELECT
                        CodigoDesembolso AS codigo,
                        RTRIM(Beneficiario) AS beneficiario,
                        ISNULL(Monto, 0) AS monto,
                        ISNULL(disponible, 0) AS disponible,
                        InteresesFechaCorte AS fechaCorte,
                        RegistroUsuario AS usuario
                    FROM ViviendaDesembolsos
                    WHERE NumeroOperacion = @operacion
                    ORDER BY CodigoDesembolso DESC";

                return cn.Query<VivDesembolsoDto>(
                    sql,
                    new { operacion }).ToList();
            });
        }

        /// <summary>
        /// Pendientes listar
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="operacion"></param>
        /// <returns></returns>
        public ErrorDto<List<VivDesembolsoPendienteDto>> Pendientes_Listar(int codEmpresa, int operacion)
        {
            return ExecuteQuery(codEmpresa, cn =>
            {
                const string sql = @"
                    SELECT
                        RTRIM(vdp.Linea) AS linea,
                        vdp.IdContacto AS idcontacto,
                        vdp.IdGarantia AS garantia,
                        RTRIM(vc.Identificacion) AS cedula,
                        RTRIM(vdp.Codigo) AS concepto,
                        RTRIM(vtd.Descripcion) AS descripcion,
                        RTRIM(vdp.Tipo) AS tipo,
                        CASE vdp.Tipo
                            WHEN 'A' THEN 'Abogado'
                            WHEN 'I' THEN 'Ingeniero'
                            ELSE ''
                        END AS destipo,
                        RTRIM(vdp.Beneficiario) AS beneficiario,
                        ISNULL(vdp.Monto, 0) AS monto,
                        ISNULL(vdp.Descuento, 0) AS descuento,
                        ISNULL(vdp.MontoGiro, 0) AS montogiro,
                        RTRIM(vdp.CodigoCuenta) AS cuenta,
                        CASE vdp.AplicaIntereses
                            WHEN 0 THEN 'NO'
                            WHEN 1 THEN 'SI'
                            ELSE ''
                        END AS aplicainteres,
                        RTRIM(vdp.Usuario) AS usuario,
                        vdp.Fecha AS fecha
                    FROM viviendaGarantia vg
                    INNER JOIN ViviendaDesembolsosPendientes vdp
                        ON vg.IdGarantia = vdp.IdGarantia
                    INNER JOIN ViviendaTiposDesembolsos vtd
                        ON vdp.Codigo = vtd.Codigo
                    INNER JOIN ViviendaContactos vc
                        ON vdp.IdContacto = vc.IdContacto
                    WHERE vdp.estado = 'P'
                        AND vg.NumeroOperacion = @operacion
                    ORDER BY vdp.Fecha DESC";

                return cn.Query<VivDesembolsoPendienteDto>(
                    sql,
                    new { operacion }).ToList();
            });
        }

        /// <summary>
        /// Bancos listar
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="usuario"></param>
        /// <returns></returns>
        public ErrorDto<List<DropDownListaGenericaModel>> Bancos_Listar(int codEmpresa, string usuario)
        {
            return ExecuteQuery(codEmpresa, cn =>
            {
                const string sql = @"EXEC spCrd_SGT_Bancos @usuario";

                return cn.Query<short, string, DropDownListaGenericaModel>(
                    sql,
                    (idx, itmx) => new DropDownListaGenericaModel
                    {
                        item = idx.ToString(),
                        descripcion = itmx
                    },
                    new { usuario },
                    splitOn: "ITMX").ToList();
            });
        }

        /// <summary>
        /// Cuenta listar
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="bancoId"></param>
        /// <returns></returns>
        public ErrorDto<List<DropDownListaGenericaModel>> Cuentas_Listar(int codEmpresa, string bancoId)
        {
            return ExecuteQuery(codEmpresa, cn =>
            {
                const string sql = @"EXEC spSys_Cuentas_Bancarias '', @bancoId, 1";

                return cn.Query<string, string, DropDownListaGenericaModel>(
                    sql,
                    (id, desc) => new DropDownListaGenericaModel
                    {
                        item = id.ToString(),
                        descripcion = desc
                    },
                    new { bancoId },
                    splitOn: "ITMX"
                ).ToList();
            });
        }

        /// <summary>
        /// Conceptos listar
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <returns></returns>
        public ErrorDto<List<ConceptoApiDto>> Conceptos_Listar(int codEmpresa)
        {
            return ExecuteQuery(codEmpresa, cn =>
            {
                const string sql = @"
                            SELECT RTRIM(codigo) AS item,RTRIM(descripcion) AS descripcion,
                    ISNULL(aplicaInteres, 0) AS aplicaIntereses
                FROM ViviendaTiposDesembolsos";

                return cn.Query<ConceptoApiDto>(sql).ToList();
            });
        }

        /// <summary>
        /// Permite desembolso
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="operacion"></param>
        /// <param name="index"></param>
        /// <returns></returns>
        public ErrorDto<bool> PermiteDesembolso(int codEmpresa, int operacion, int index)
        {
            var response = new ErrorDto<bool>();

            try
            {
                using var cn = new SqlConnection(
                    _portalDb.ObtenerDbConnStringEmpresa(codEmpresa));

                string sql;

                if (index == 2)
                {
                    sql = @"
                SELECT COUNT(*) 
                FROM REG_CREDITOS
                WHERE ESTADOSOL = 'F'
                AND ID_SOLICITUD = @Operacion
            ";
                }
                else
                {
                    sql = SqlPermiteDesembolsoNuevo;
                }

                var result = cn.ExecuteScalar<int>(sql, new
                {
                    Operacion = operacion
                });

                response.Result = result > 0;
            }
            catch (Exception ex)
            {
                response.Code = -1;
                response.Description = ex.Message;
            }

            return response;
        }

        /// <summary>
        /// Activa el desembolso pendiente
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="request"></param>
        /// <returns></returns>
        public ErrorDto<bool> ActivarDesembolsoPendiente(int codEmpresa, ActivarDesembolsoPendienteRequestDto request)
        {
            return ExecuteQuery(codEmpresa, cn => ActivarPendiente(cn, request));
        }

        public static bool ActivarPendiente(SqlConnection cn, ActivarDesembolsoPendienteRequestDto request)
        {
            const string pendiente = @"
                SELECT Monto FROM dbo.ViviendaDesembolsosPendientes
                WHERE IdGarantia = @garantia AND Linea = @linea AND Tipo = @tipo
                  AND IdContacto = @contacto AND Estado = 'P'";
            var monto = cn.QuerySingleOrDefault<decimal?>(pendiente, request)
                ?? throw new InvalidOperationException("El desembolso ya no está pendiente para ese contacto. Actualice la lista.");
            var descuento = request.descuento ?? 0;
            if (descuento < 0 || descuento > monto)
                throw new InvalidOperationException("El descuento debe estar entre cero y el monto del desembolso pendiente.");

            ValidarDisponiblePendiente(cn, request.garantia, request.operacion, request.disponibleOriginal, request.disponible);

            var p = new DynamicParameters();

            p.Add("@Contacto", request.contacto);
            p.Add("@Tipo", request.tipo);
            p.Add("@Garantia", request.garantia);
            p.Add("@LineaDesembolso", request.linea);
            p.Add("@Usuario", request.usuario);

            p.Add("@Descuento", descuento, DbType.Decimal, precision: 12, scale: 2);
            p.Add("@Disponible", request.disponible, DbType.Decimal, precision: 13, scale: 2);

            p.Add("@FechaCorte", request.fechaCorte);
            p.Add("@FechaUltimoCorte", request.fechaUltimoCorte);

            p.Add("@InteresesActualDias", request.diasActuales);
            p.Add("@InteresesActualMonto", request.interesesActuales, DbType.Decimal, precision: 12, scale: 2);

            p.Add("@InteresesAcumDias", request.diasAcumulados);
            p.Add("@InteresesAcumMonto", request.interesesAcumulados, DbType.Decimal, precision: 12, scale: 2);

            cn.Execute(
                "dbo.spCRDViviendaDesembolsoPendienteActiva",
                p,
                commandType: CommandType.StoredProcedure
            );

            return true;
        }


        /// <summary>
        /// Cambia desembolso pendiente
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="request"></param>
        /// <returns></returns>
        public ErrorDto<CambioPendienteResponseDto> Pendiente_Cambiar(int codEmpresa, CambioPendienteRequestDto request)
        {
            return ExecuteQuery(codEmpresa, cn => CambiarProfesional(cn, request));
        }

        public static CambioPendienteResponseDto CambiarProfesional(SqlConnection cn, CambioPendienteRequestDto request)
        {
            const string sql = @"
                IF NOT EXISTS (
                    SELECT 1 FROM dbo.ViviendaDesembolsosPendientes P
                    INNER JOIN dbo.ViviendaContactos C ON C.IdContacto = @contacto
                        AND C.Estado = 'A' AND C.TipoProfesional = P.Tipo
                    WHERE P.IdGarantia = @garantia AND P.Linea = @linea AND P.Estado = 'P'
                        AND P.Tipo = @tipo AND P.Tipo IN ('A', 'I') AND ISNULL(P.IdContacto, 0) <> C.IdContacto
                )
                BEGIN
                    SELECT 0 AS Pass, 'Seleccione otro profesional activo del mismo tipo para el desembolso pendiente.' AS Mensaje;
                    RETURN;
                END
                EXEC dbo.spVivDesembolso_Pendiente_Cambios @garantia, @tipo, @linea, @contacto, @usuario;";

            return cn.QueryFirst<CambioPendienteResponseDto>(sql, request);
        }

        /// <summary>
        /// Agrega desembolso pendiente
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="request"></param>
        /// <returns></returns>
        public ErrorDto<bool> Pendiente_Agregar(int codEmpresa, AgregarPendienteRequestDto request)
        {
            return ExecuteQuery(codEmpresa, cn => AgregarPendiente(cn, request));
        }

        public static bool AgregarPendiente(SqlConnection cn, AgregarPendienteRequestDto request)
        {
            if (request.monto is null or < 1 || string.IsNullOrWhiteSpace(request.beneficiario))
                throw new InvalidOperationException("Complete el beneficiario y el monto del desembolso.");

            const string seleccion = @"
                SELECT 1 FROM dbo.ViviendaContactos
                WHERE IdContacto = @contacto AND Estado = 'A'
                  AND EXISTS (SELECT 1 FROM dbo.ViviendaTiposDesembolsos WHERE Codigo = @tipoDesembolso AND Estado = 'A')";
            if (cn.ExecuteScalar<int>(seleccion, request) != 1)
                throw new InvalidOperationException("Seleccione un contacto y un tipo de desembolso activos.");

            var bruto = ValidarDisponiblePendiente(cn, request.garantia, request.operacion, request.disponibleOriginal, request.disponible);
            var disponible = decimal.Round(bruto - request.monto.Value, 2, MidpointRounding.AwayFromZero);
            if (disponible < 0 || request.disponible != disponible)
                throw new InvalidOperationException("El nuevo disponible no corresponde al monto solicitado. Actualice la operación.");

            var p = new DynamicParameters();

            p.Add("@IdContacto", request.contacto);
            p.Add("@IdGarantia", request.garantia);
            p.Add("@TipoDesembolso", request.tipoDesembolso);
            p.Add("@Beneficiario", request.beneficiario);

            p.Add("@Monto", request.monto, DbType.Decimal, precision: 12, scale: 2);

            p.Add("@AplicaIntereses", request.aplicaIntereses);
            p.Add("@Usuario", request.usuario);

            p.Add("@Fecha", request.fecha);

            p.Add("@Disponible", disponible, DbType.Decimal, precision: 14, scale: 2);

            cn.Execute(
                "dbo.spCRDVivDesembolsosPendientes_A",
                p,
                commandType: CommandType.StoredProcedure
            );

            return true;
        }

        /// <summary>
        /// Guarda detalle de desembolso
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="detalles"></param>
        /// <returns></returns>
        public ErrorDto<bool> DesembolsoDetalle_Guardar(int codEmpresa, List<DesembolsoDetalleDto> detalles)
        {
            var response = new ErrorDto<bool>();

            try
            {
                using var cn = new SqlConnection(
                    _portalDb.ObtenerDbConnStringEmpresa(codEmpresa));

                cn.Open();
                using var tx = cn.BeginTransaction();

                foreach (var item in detalles)
                {
                    var p = new DynamicParameters();

                    p.Add("@CodigoDesembolso", item.codigodesembolso);
                    p.Add("@Codigo", item.codigo);
                    p.Add("@Monto", item.monto, DbType.Decimal, precision: 12, scale: 2);
                    p.Add("@RegistroUsuario", item.usuario);

                    cn.Execute(
                        "dbo.spCRDVivDesembolsoDetalle_A",
                        p,
                        transaction: tx,
                        commandType: CommandType.StoredProcedure
                    );
                }

                tx.Commit();
                response.Result = true;
            }
            catch (Exception ex)
            {
                response.Code = -1;
                response.Description = ex.Message;
            }

            return response;
        }

        private const string SqlPermiteDesembolsoNuevo = @"
            SELECT COUNT(*)
            FROM dbo.REG_CREDITOS R
            INNER JOIN dbo.ViviendaDesembolsosDisponible D WITH (UPDLOCK)
                ON R.ID_SOLICITUD = D.NumeroOperacion
            WHERE R.ID_SOLICITUD = @Operacion AND R.ESTADO IN ('A','C')
              AND R.ESTADOSOL = 'F' AND R.EMITIR NOT IN ('CK','TE')
              AND D.Disponible > 0";

        public static void ValidarDesembolsoNuevo(SqlConnection cn, SqlTransaction tx, ViviendaDesembolsoRequestDto request)
        {
            int operacion = request.numeroOperacion ?? 0;
            if (cn.ExecuteScalar<int>(SqlPermiteDesembolsoNuevo, new { operacion }, tx) == 0)
                throw new InvalidOperationException("La operación no está habilitada para realizar desembolsos.");

            var calculo = LeerCalculo(cn, operacion, tx);
            decimal bruto = ValidarSaldoOriginal(calculo, request.disponibleOriginal);
            decimal acumulado = calculo.IntAcumulado ?? 0;
            decimal pago = (request.monto ?? 0) + (request.interesesActualMonto ?? 0);
            decimal nuevoDisponible = bruto - pago - (request.aplicaIntereses == 1 ? acumulado : 0);
            if (request.monto is null or <= 0 || request.interesesActualMonto < 0 ||
                pago > bruto - acumulado || nuevoDisponible < 0 || request.disponible != nuevoDisponible ||
                request.detalles.Sum(d => d.monto) != request.monto)
                throw new InvalidOperationException("Revise el monto del desembolso, sus conceptos y el disponible.");
        }

        /// <summary>
        /// Guarda desembolso
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="request"></param>
        /// <returns></returns>
        public ErrorDto<int> Desembolso_Guardar(int codEmpresa, ViviendaDesembolsoRequestDto request)
        {
            var response = new ErrorDto<int>();

            using var cn = new SqlConnection(
                _portalDb.ObtenerDbConnStringEmpresa(codEmpresa));

            cn.Open();
            using var tx = cn.BeginTransaction();

            try
            {
                ValidarDesembolsoNuevo(cn, tx, request);
                var p = new DynamicParameters();

                p.Add("@CodigoDesembolso", request.codigodesembolso, DbType.Int32, ParameterDirection.InputOutput);
                p.Add("@NumeroOperacion", request.numeroOperacion);
                p.Add("@RegistroUsuario", request.registroUsuario);
                p.Add("@Beneficiario", request.beneficiario);

                p.Add("@Monto", request.monto, DbType.Decimal, precision: 13, scale: 2);
                p.Add("@Detalle", request.detalle);
                p.Add("@Disponible", request.disponible, DbType.Decimal, precision: 13, scale: 2);

                p.Add("@AplicaIntereses", request.aplicaIntereses);
                p.Add("@FechaCorte", request.fechaCorte);
                p.Add("@FechaUltimoCorte", request.fechaUltimoCorte);

                p.Add("@InteresesActualDias", request.interesesActualDias);
                p.Add("@InteresesActualMonto", request.interesesActualMonto, DbType.Decimal, precision: 12, scale: 2);

                p.Add("@InteresesAcumDias", request.interesesAcumDias);
                p.Add("@InteresesAcumMonto", request.interesesAcumMonto, DbType.Decimal, precision: 12, scale: 2);

                p.Add("@BancoCodigo", request.bancoCodigo);
                p.Add("@BancoEmitir", request.bancoEmitir);
                p.Add("@BancoCuenta", request.bancoCuenta);
                p.Add("@Identificacion", request.identificacion);

                var id = cn.QueryFirstOrDefault<int>(
                    "dbo.spCRDVivDesembolsos_A",
                    p,
                    transaction: tx,
                    commandType: CommandType.StoredProcedure
                );

                int idDesembolso = id > 0
                    ? id
                    : p.Get<int>("@CodigoDesembolso");

                if (idDesembolso <= 0)
                {
                    tx.Rollback();

                    response.Code = -1;
                    response.Description = "No se pudo generar el desembolso";

                    return response;
                }


                foreach (var item in request.detalles)
                {
                    var pd = new DynamicParameters();

                    pd.Add("@CodigoDesembolso", idDesembolso);
                    pd.Add("@Codigo", item.codigo);
                    pd.Add("@Monto", item.monto, DbType.Decimal, precision: 12, scale: 2);
                    pd.Add("@RegistroUsuario", request.registroUsuario);

                    cn.Execute(
                        "dbo.spCRDVivDesembolsoDetalle_A",
                        pd,
                        transaction: tx,
                        commandType: CommandType.StoredProcedure
                    );
                }
                tx.Commit();

                response.Result = idDesembolso;
            }
            catch (Exception ex)
            {
                tx.Rollback();

                response.Code = -1;
                response.Description = ex.Message;
            }

            return response;
        }

        /// <summary>
        /// Obtiene cedulas
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <returns></returns>
        public ErrorDto<List<DropDownListaGenericaModel>> Cedulas_Listar(int codEmpresa)
        {
            return ExecuteQuery(codEmpresa, cn =>
            {
                const string sql = @"
                        SELECT DISTINCT
                            RTRIM(rc.cedula) AS item,
                            RTRIM(p.nombre) AS descripcion
                        FROM reg_creditos rc
                        INNER JOIN SOCIOS p
                            ON rc.cedula = p.cedula
                        WHERE rc.estadosol = 'F'
                        ORDER BY descripcion";

                return cn.Query<DropDownListaGenericaModel>(sql).ToList();
            });
        }

        /// <summary>
        /// Obtiene contactos
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="tipo"></param>
        /// <returns></returns>
        public ErrorDto<List<DropDownListaGenericaModel>> Contactos_Listar(int codEmpresa, string tipo)
        {
            return ExecuteQuery(codEmpresa, cn =>
            {
                const string sql = @"
                       SELECT 
                           RTRIM(idContacto) AS item,
                           RTRIM(Nombre) AS descripcion
                       FROM ViviendaContactos
                       WHERE Estado = 'A'
                         AND (@tipo <> 'F' OR TipoContacto = 'F')
                       ORDER BY Nombre
        ";

                return cn.Query<DropDownListaGenericaModel>(sql, new { tipo }).ToList();
            });
        }


        /// <summary>
        /// Obtiene tipo de desembolso
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <returns></returns>
        public ErrorDto<List<ConceptoApiDto>> TiposDesembolso_Listar(int codEmpresa)
        {
            return ExecuteQuery(codEmpresa, cn =>
            {
                const string sql = @"
            SELECT 
                RTRIM(Codigo) AS item,
                RTRIM(Descripcion) AS descripcion,
                ISNULL(AplicaInteres, 0) AS aplicaIntereses
            FROM ViviendaTiposDesembolsos
            WHERE Estado = 'A'
            ORDER BY Codigo
        ";

                return cn.Query<ConceptoApiDto>(sql).ToList();
            });
        }

        /// <summary>
        /// Obtiene garantias
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="operacion"></param>
        /// <returns></returns>
        public ErrorDto<List<DropDownListaGenericaModel>> Garantias_Listar(int codEmpresa, int operacion)
        {
            return ExecuteQuery(codEmpresa, cn =>
            {
                const string sql = @"
            SELECT 
                IdGarantia AS item,
                NumeroFinca AS descripcion
            FROM ViviendaGarantia
            WHERE NumeroOperacion = @operacion
            ORDER BY IdGarantia
        ";

                return cn.Query<DropDownListaGenericaModel>(sql, new { operacion }).ToList();
            });
        }

    }
}
