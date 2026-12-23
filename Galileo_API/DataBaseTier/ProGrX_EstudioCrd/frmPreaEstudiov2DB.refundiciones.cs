using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX_EstudioCrd;
using System.Data;

namespace Galileo_API.DataBaseTier.ProGrX_EstudioCrd
{
    public partial class FrmPreaEstudiov2DB
    {
        /// <summary>
        /// Consulta las refundiciones del expediente. Fiel a VB6 sbRefundiciones_Load
        /// (frmPreaEstudiov2.frm línea ~17313): exec spCrdPreaConsultaRefundicionesPreanalisis
        /// '&lt;expediente&gt;', '&lt;fechaFormaliza yyyy-mm-dd&gt;', '&lt;codGarantia&gt;'.
        /// Si fechaFormaliza es null, usa GETDATE() del servidor SQL (fxFechaServidor).
        /// Totales replican sbRefundiciones_Calcula: saldo y cuota se suman con
        /// Aplica=1/Apl_Mora=0; la mora suma cargos, principal e intereses cuando ambos son 1.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa donde se consulta el expediente.</param>
        /// <param name="cod_preanalisis">Código del expediente de preanálisis.</param>
        /// <param name="cod_garantia">Código de garantía seleccionado en el crédito.</param>
        /// <param name="fechaFormaliza">Fecha utilizada para calcular las refundiciones.</param>
        /// <returns>Operaciones disponibles y totales de refundición.</returns>
        public ErrorDto<FrmPreaEstudiov2RefundicionesResponse> Prea_frmPreaEstudiov2_Refundiciones_Consultar(
            int codEmpresa,
            string cod_preanalisis,
            string cod_garantia,
            DateTime? fechaFormaliza = null)
        {
            try
            {
                using var connection = DbHelper.OpenConnection(_portalDb, codEmpresa);

                return DbHelper.CreateOkResponse(ConsultarRefundiciones(
                    connection, cod_preanalisis, cod_garantia, fechaFormaliza));
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse(
                    ex.Message,
                    -1,
                    new FrmPreaEstudiov2RefundicionesResponse());
            }
        }

        private static FrmPreaEstudiov2RefundicionesResponse ConsultarRefundiciones(
            IDbConnection connection, string cod_preanalisis, string cod_garantia,
            DateTime? fechaFormaliza, IDbTransaction? transaction = null)
        {
            // Fiel a VB6 fxFechaServidor: si el cliente no envía fecha, usa GETDATE() del SQL Server.
            var fechaBloqueo = fechaFormaliza?.Date
                ?? connection.Query<DateTime>("SELECT CAST(dbo.MyGetdate() AS DATE)", transaction: transaction).Single();

            const string sql = "EXEC spCrdPreaConsultaRefundicionesPreanalisis @Expediente, @Fecha, @Garantia";
            var refundiciones = connection.Query<FrmPreaEstudiov2RefundicionDto>(
                sql,
                new
                {
                    Expediente = cod_preanalisis.Trim(),
                    Fecha = fechaBloqueo,
                    Garantia = (cod_garantia ?? string.Empty).Trim()
                }, transaction
            ).ToList();

            return new FrmPreaEstudiov2RefundicionesResponse
            {
                refundiciones = refundiciones,
                total_refunde = refundiciones.Where(r => r.Aplica && !r.Apl_Mora).Sum(r => r.saldo),
                total_cuotas = refundiciones.Where(r => r.Aplica && !r.Apl_Mora).Sum(r => r.cuota),
                total_mora = refundiciones
                    .Where(r => r.Aplica && r.Apl_Mora)
                    .Sum(r => r.Cargos + r.Mora_principal + r.Mora_intereses),
                fecha_servidor = fechaBloqueo
            };
        }

        public ErrorDto<FrmPreaEstudiov2RefundicionesResponse> Prea_frmPreaEstudiov2_Refundiciones_SeleccionarTodo(
            int codEmpresa, FrmPreaEstudiov2RefundicionesSeleccionRequest request, string cod_garantia)
        {
            try
            {
                using var connection = DbHelper.OpenConnection(_portalDb, codEmpresa);
                connection.Open();
                using var transaction = connection.BeginTransaction();
                var expediente = request.cod_preanalisis.Trim();
                var operaciones = request.operaciones.Distinct().ToArray();
                const string editable = @"SELECT COUNT(*) FROM dbo.CRD_PREA_PREANALISIS WITH (UPDLOCK)
                    WHERE COD_PREANALISIS = @Expediente AND (INDICADOR_EDITABLE = 1 OR COD_ESTADO_V2 = 'RECI'
                        OR (ISNULL(COD_ESTADO_V2, '') = '' AND ESTADO IN ('R', 'P')))";
                if (connection.ExecuteScalar<int>(editable, new { Expediente = expediente }, transaction) == 0)
                    throw new InvalidOperationException("El expediente no permite modificar refundiciones.");

                var actual = ConsultarRefundiciones(connection, expediente, cod_garantia, request.fecha_formaliza, transaction);
                var permitidas = actual.refundiciones.Where(f => f.NO_BLOQUEO == 0)
                    .Select(f => f.id_solicitud).ToHashSet();
                if (!operaciones.All(permitidas.Contains))
                    throw new InvalidOperationException("La lista de operaciones permitidas cambió. Vuelva a consultar el expediente.");

                // Aplicar Mora se conserva tal como está en cada operación.
                const string sql = @"UPDATE dbo.CRD_PREA_REFUNDICIONES SET Aplica = @Aplica
                    WHERE COD_PREANALISIS = @Expediente AND ID_SOLICITUD IN @Operaciones";
                connection.Execute(sql, new { Expediente = expediente, Operaciones = operaciones, Aplica = request.aplica }, transaction);

                var resultado = ConsultarRefundiciones(connection, expediente, cod_garantia, actual.fecha_servidor, transaction);
                var confirmadas = resultado.refundiciones.Where(f => f.Aplica == request.aplica)
                    .Select(f => f.id_solicitud).ToHashSet();
                if (!operaciones.All(confirmadas.Contains))
                    throw new InvalidOperationException("No se pudo guardar la selección completa de refundiciones.");

                transaction.Commit();
                return DbHelper.CreateOkResponse(resultado);
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse(ex.Message, -1, new FrmPreaEstudiov2RefundicionesResponse());
            }
        }

        /// <summary>
        /// Actualiza (recalcula) las refundiciones del expediente. Fiel a VB6
        /// btnRefundiciones_Actualiza_Click (frmPreaEstudiov2.frm línea ~13669):
        /// exec spCrdPreaRefundicionesActualiza '&lt;expediente&gt;'.
        /// </summary>
        public ErrorDto<FrmPreaEstudiov2RefundicionesResponse> Prea_frmPreaEstudiov2_Refundiciones_Actualizar(
            int codEmpresa,
            FrmPreaEstudiov2RefundicionesActualizarRequest request,
            string cod_garantia,
            DateTime? fechaFormaliza = null)
        {
            try
            {
                using var connection = _portalDb.CreateConnection(codEmpresa);

                const string sql = "EXEC spCrdPreaRefundicionesActualiza @Expediente";
                connection.Execute(sql, new { Expediente = request.cod_preanalisis.Trim() });
            }
            catch (Exception ex)
            {
                return new ErrorDto<FrmPreaEstudiov2RefundicionesResponse>
                {
                    Code = -1,
                    Description = ex.Message,
                    Result = new FrmPreaEstudiov2RefundicionesResponse()
                };
            }

            return Prea_frmPreaEstudiov2_Refundiciones_Consultar(codEmpresa, request.cod_preanalisis, cod_garantia, fechaFormaliza);
        }

        /// <summary>
        /// Actualiza los checkboxes Aplica / Apl_Mora de una fila de refundición. Fiel a VB6
        /// gRefunde_ButtonClicked (frmPreaEstudiov2.frm línea ~16073):
        /// update CRD_PREA_REFUNDICIONES set Aplica = &lt;0/1&gt;, Apl_Mora = &lt;0/1&gt;
        /// where cod_PreAnalisis = '&lt;expediente&gt;' and id_solicitud = &lt;id&gt;.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa donde se actualiza el expediente.</param>
        /// <param name="request">Operación y valores de Aplica/Apl_Mora que se persisten.</param>
        /// <param name="cod_garantia">Código de garantía utilizado al recargar la lista.</param>
        /// <returns>Operaciones y totales recalculados después de actualizar la fila.</returns>
        public ErrorDto<FrmPreaEstudiov2RefundicionesResponse> Prea_frmPreaEstudiov2_Refundiciones_ToggleAplica(
            int codEmpresa,
            FrmPreaEstudiov2RefundicionToggleRequest request,
            string cod_garantia)
        {
            try
            {
                using var connection = DbHelper.OpenConnection(_portalDb, codEmpresa);

                const string sql = @"UPDATE CRD_PREA_REFUNDICIONES
                    SET Aplica = @Aplica, Apl_Mora = @AplMora
                    WHERE cod_PreAnalisis = @Expediente AND id_solicitud = @IdSolicitud";
                connection.Execute(sql, new
                {
                    Aplica = request.aplica ? 1 : 0,
                    AplMora = request.apl_mora ? 1 : 0,
                    Expediente = request.cod_preanalisis.Trim(),
                    IdSolicitud = request.id_solicitud
                });
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse(
                    ex.Message,
                    -1,
                    new FrmPreaEstudiov2RefundicionesResponse());
            }

            return Prea_frmPreaEstudiov2_Refundiciones_Consultar(codEmpresa, request.cod_preanalisis, cod_garantia);
        }
    }
}
