using Galileo.DataBaseTier;
using Dapper;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX_EstudioCrd;
using System.Data;

namespace Galileo_API.DataBaseTier.ProGrX_EstudioCrd
{
    public partial class FrmPreaEstudiov2DB
    {
        // Cada fila genera dos escrituras. El límite técnico admite diez años de historial mensual.
        private const int MaximoFilasSalarios = 120;

        public ErrorDto<AnalisisSalariosDto> Prea_frmPreaEstudiov2_AnalisisSalarios(
            int codEmpresa, AnalisisSalariosRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.cod_preanalisis))
                return DbHelper.CreateErrorResponse<AnalisisSalariosDto>("Seleccione un expediente.", -2);

            return DbHelper.WithConn(_portalDb, codEmpresa, connection =>
                AnalisisSalariosDB.Consultar(connection, request));
        }

        // Misma institución y rango inclusivo de spCrd_Prea_NumPagos, en una sola lectura.
        private static List<PeriodoTresPagosDto> PeriodosTresPagos(IDbConnection connection,
            string expediente) =>
            connection.Query<PeriodoTresPagosDto>(@"
                SELECT CONVERT(date, T.INICIO) AS inicio, CONVERT(date, T.CORTE) AS corte
                FROM dbo.CRD_PREA_PREANALISIS P
                JOIN dbo.SOCIOS S ON S.CEDULA = P.CEDULA
                JOIN dbo.CRD_PREA_TABLA_PAGOS T ON T.COD_INSTITUCION = S.COD_INSTITUCION
                WHERE P.COD_PREANALISIS = @Expediente AND T.NPAGOS = 3
                  AND T.INICIO IS NOT NULL AND T.CORTE IS NOT NULL",
                new { Expediente = expediente }).ToList();

        /// <summary>
        /// Guarda la "Tabla de Salarios" (gSalarios en VB6). VB6: sbSalarios_Guardar
        /// (frmPreaEstudiov2.frm línea ~13737):
        ///   1. EXEC spCrdPreaEliminarSalarios '&lt;expediente&gt;' (elimina los registros)
        ///   2. Por cada fila: EXEC spCrdPreaGeneraSalariosSistema '&lt;expediente&gt;',
        ///      &lt;salario_s&gt;, '&lt;fecha&gt;', &lt;orden&gt;, &lt;ca&gt;, &lt;mes&gt;
        ///   3. Por cada fila: EXEC spCrdPreaGeneraSalariosConsultaLinea '&lt;expediente&gt;',
        ///      &lt;salario_rh&gt;, '&lt;fecha&gt;', &lt;orden&gt;, &lt;ca&gt;, &lt;mes&gt;
        /// En VB6 no hay un botón "Guardar" explícito para esta grilla — se dispara
        /// automáticamente tras pegar desde Excel o tras "Registro Inicial" (traer
        /// salarios anteriores del socio). En Angular se dispara al agregar/eliminar
        /// una fila de la tabla, que es el equivalente más cercano a "la grilla cambió".
        /// </summary>
        public ErrorDto<List<FrmPreaEstudiov2SalarioDetalleDto>> Prea_frmPreaEstudiov2_TablaSalarios_Guardar(
            int codEmpresa,
            FrmPreaEstudiov2TablaSalariosGuardarRequest request)
        {
            var result = DbHelper.CreateOkResponse(new List<FrmPreaEstudiov2SalarioDetalleDto>());

            var codPreanalisis = (request?.cod_preanalisis ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(codPreanalisis))
            {
                result.Code = -2;
                result.Description = "Debe indicar el expediente.";
                return result;
            }

            try
            {
                using var connection = DbHelper.OpenConnection(_portalDb, codEmpresa);
                connection.Open();
                Prea_frmPreaEstudiov2_TablaSalarios_Reemplazar(connection, codPreanalisis, request!.tabla_salarios);

                result.Result = ObtenerTablaSalarios(connection, codPreanalisis);
            }
            catch (PreaSalariosValidacionException ex)
            {
                result.Code = -2;
                result.Description = ex.Message;
            }
            catch (Exception ex)
            {
                result.Code = -1;
                result.Description = ex.Message;
            }

            return result;
        }

        /// <summary>
        /// Reemplaza las filas de la tabla de salarios usando los mismos procedimientos
        /// de sbSalarios_Guardar de ProGrX.
        /// </summary>
        /// <param name="connection">Conexión abierta a la base de datos de la empresa.</param>
        /// <param name="codPreanalisis">Código del expediente que recibe los salarios.</param>
        /// <param name="filas">Filas salariales que se deben persistir.</param>
        private static void Prea_frmPreaEstudiov2_TablaSalarios_Reemplazar(
            IDbConnection connection,
            string codPreanalisis,
            List<FrmPreaEstudiov2SalarioDetalleDto>? filas)
        {
            if (filas is null)
                throw new PreaSalariosValidacionException("Debe enviar la tabla de salarios.");

            var automatico = ParametrosGlobales.Leer(connection).AnalisisAutomatico;
            ValidarFilasSalarios(filas, automatico);

            if (connection.State != ConnectionState.Open) connection.Open();
            using var transaction = connection.BeginTransaction();
            // Se bloquea el expediente para impedir dos reemplazos intercalados.
            var editable = connection.QuerySingleOrDefault<int?>(
                @"SELECT CASE WHEN INDICADOR_EDITABLE = 1 THEN 1 ELSE 0 END
                  FROM CRD_PREA_PREANALISIS WITH (UPDLOCK, HOLDLOCK)
                  WHERE COD_PREANALISIS = @Expediente",
                new { Expediente = codPreanalisis }, transaction);
            if (editable is null) throw new PreaSalariosValidacionException("No se encontró el expediente.");
            if (editable != 1) throw new PreaSalariosValidacionException("El expediente no permite modificar salarios.");

            connection.Execute(
                "EXEC spCrdPreaEliminarSalarios @Expediente",
                new { Expediente = codPreanalisis }, transaction);

            foreach (var sistema in new[] { true, false })
            {
                var procedimiento = sistema ? "dbo.spCrdPreaGeneraSalariosSistema"
                                           : "dbo.spCrdPreaGeneraSalariosConsultaLinea";
                var orden = 0;
                foreach (var fila in filas)
                {
                    orden++;
                    var valores = new TablaSalariosParametros
                    {
                        CodPreanalisis = codPreanalisis,
                        Fila = fila,
                        Orden = orden,
                        Salario = sistema ? fila.salario_s : fila.salario_rh
                    };
                    connection.Execute(procedimiento, Prea_frmPreaEstudiov2_TablaSalarios_Parametros(valores, automatico),
                        transaction, commandType: CommandType.StoredProcedure);
                }
            }
            if (automatico) AnalisisSalariosDB.RegistrarEstadisticaRH(connection, transaction, codPreanalisis, filas);
            transaction.Commit();
        }

        private static void ValidarFilasSalarios(
            IReadOnlyList<FrmPreaEstudiov2SalarioDetalleDto> filas, bool automatico)
        {
            if (automatico && filas.Count > 12)
                throw new PreaSalariosValidacionException("La tabla de análisis admite hasta 12 meses.");
            if (filas.Count > MaximoFilasSalarios)
                throw new PreaSalariosValidacionException($"La tabla de salarios admite hasta {MaximoFilasSalarios} filas.");

            var numeroFila = 0;
            foreach (var fila in filas)
            {
                numeroFila++;
                if (fila is null || !fila.fecha.HasValue || fila.fecha.Value.Year < 1753)
                    throw new PreaSalariosValidacionException($"Debe indicar una fecha válida del salario en la fila {numeroFila}.");
                if (automatico && (fila.monto_aguinaldo_escolar < 0 || fila.monto_aguinaldo_escolar > fila.ca))
                    throw new PreaSalariosValidacionException($"Revise el aguinaldo o salario escolar en la fila {numeroFila}.");
                if (fila.mes < 0)
                    throw new PreaSalariosValidacionException($"El mes de la fila {numeroFila} no puede ser negativo.");
            }
        }

        /// <summary>
        /// Crea los parámetros comunes para registrar una fila de la tabla de salarios.
        /// </summary>
        private static DynamicParameters Prea_frmPreaEstudiov2_TablaSalarios_Parametros(TablaSalariosParametros valores, bool automatico)
        {
            var parameters = new DynamicParameters();
            parameters.Add("@COD_PREANALISIS", valores.CodPreanalisis, DbType.String);
            parameters.Add("@SALARIOSISTEMA", valores.Salario, DbType.Decimal);
            parameters.Add("@FECHA", valores.Fila.fecha, DbType.Date);
            parameters.Add("@ORDEN", valores.Orden, DbType.Int32);
            parameters.Add("@MONTO_CA", valores.Fila.ca, DbType.Decimal);
            parameters.Add("@MES_RH", valores.Fila.mes, DbType.Int32);
            if (automatico)
            {
                parameters.Add("@TRES_PAGOS", valores.Fila.tres_pagos, DbType.Boolean);
                parameters.Add("@MONTO_AGUINALDO_ESCOLAR", valores.Fila.monto_aguinaldo_escolar, DbType.Decimal);
                parameters.Add("@IND_JUSTIFICACION", valores.Fila.ind_justificacion, DbType.Boolean);
            }
            return parameters;
        }

        public sealed class PreaSalariosValidacionException(string message) : Exception(message);

        private sealed class TablaSalariosParametros
        {
            public string CodPreanalisis { get; init; } = string.Empty;
            public FrmPreaEstudiov2SalarioDetalleDto Fila { get; init; } = new();
            public int Orden { get; init; }
            public decimal Salario { get; init; }
        }

        /// <summary>
        /// EXEC spCrdPreaAsignaOficina '&lt;expediente&gt;', '&lt;cod_oficina&gt;', &lt;id_promotor o Null&gt;
        /// VB6: btnOficinaCambia_Click (frmPreaEstudiov2.frm línea ~13541). Validaciones
        /// replicadas: no permitido si el expediente está Aprobado (estado 'A'), ni si es
        /// un sub-expediente (solo el expediente principal permite este cambio).
        /// </summary>
        public ErrorDto<string> Prea_frmPreaEstudiov2_OficinaEjecutivo_Cambiar(
            int codEmpresa,
            FrmPreaEstudiov2OficinaEjecutivoCambiarRequest request)
        {
            var result = new ErrorDto<string>
            {
                Code = 0,
                Description = "Ok",
                Result = string.Empty
            };

            var codPreanalisis = (request.cod_preanalisis ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(codPreanalisis))
            {
                result.Code = -2;
                result.Description = "Debe indicar el expediente.";
                return result;
            }

            try
            {
                using var connection = _portalDb.CreateConnection(codEmpresa);

                var estadoActual = connection.QueryFirstOrDefault<string>(
                    "SELECT Estado FROM CRD_PREA_PREANALISIS WHERE cod_preanalisis = @Expediente",
                    new { Expediente = codPreanalisis });

                if (string.Equals(estadoActual, "A", StringComparison.OrdinalIgnoreCase))
                {
                    result.Code = -1;
                    result.Description = "No se puede cambiar la Oficina de un expediente que ya ha sido APROBADO.";
                    return result;
                }

                if (codPreanalisis.Contains('-'))
                {
                    result.Code = -1;
                    result.Description = "No se puede CAMBIAR la Oficina de un expediente secundario, por favor seleccione el expediente principal e intente de nuevo.";
                    return result;
                }

                int? idPromotor = int.TryParse(request.id_promotor, out var valorPromotor) ? valorPromotor : null;
                const string sql = "EXEC spCrdPreaAsignaOficina @Expediente, @Oficina, @IdPromotor";
                var fila = connection.QueryFirstOrDefault(sql, new
                {
                    Expediente = codPreanalisis,
                    Oficina = (request.cod_oficina ?? string.Empty).Trim(),
                    IdPromotor = idPromotor
                }) as IDictionary<string, object>;

                var respuesta = fila is null
                    ? new Dictionary<string, object>()
                    : new Dictionary<string, object>(fila, StringComparer.OrdinalIgnoreCase);
                var mensaje = GetString(respuesta, "Mensaje");
                if (respuesta.ContainsKey("Pass") && GetInt(respuesta, "Pass") != 1)
                {
                    result.Code = -1;
                    result.Description = mensaje.Length > 0 ? mensaje : "No se pudo cambiar la oficina y el ejecutivo.";
                    return result;
                }

                result.Result = mensaje.Length > 0
                    ? mensaje
                    : "Se ha actualizado la Oficina y el Ejecutivo del expediente correctamente.";
            }
            catch (PreaSalariosValidacionException ex)
            {
                result.Code = -2;
                result.Description = ex.Message;
            }
            catch (Exception ex)
            {
                result.Code = -1;
                result.Description = ex.Message;
            }

            return result;
        }
    }
}
