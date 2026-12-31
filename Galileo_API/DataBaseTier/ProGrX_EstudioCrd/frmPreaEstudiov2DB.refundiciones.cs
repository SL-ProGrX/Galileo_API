using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX_EstudioCrd;

namespace Galileo_API.DataBaseTier.ProGrX_EstudioCrd
{
    public partial class FrmPreaEstudiov2DB
    {
        /// <summary>
        /// Consulta las refundiciones del expediente. Fiel a VB6 sbRefundiciones_Load
        /// (frmPreaEstudiov2.frm línea ~17313): exec spCrdPreaConsultaRefundicionesPreanalisis
        /// '&lt;expediente&gt;', '&lt;fechaFormaliza yyyy-mm-dd&gt;', '&lt;codGarantia&gt;'.
        /// Si fechaFormaliza es null, usa GETDATE() del servidor SQL (fxFechaServidor).
        /// La mora se calcula independientemente del permiso de refundir el saldo.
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

                return DbHelper.CreateOkResponse(RefundicionesPreaDB.Consultar(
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

        public ErrorDto<FrmPreaEstudiov2RefundicionesResponse> Prea_frmPreaEstudiov2_Refundiciones_SeleccionarTodo(
            int codEmpresa, FrmPreaEstudiov2RefundicionesSeleccionRequest request, string cod_garantia)
            => GuardarSeleccionRefundiciones(codEmpresa, request, cod_garantia, null);

        /// <summary>Valida la selección individual con las mismas reglas que la masiva.</summary>
        public ErrorDto<FrmPreaEstudiov2RefundicionesResponse> Prea_frmPreaEstudiov2_Refundiciones_ToggleAplica(
            int codEmpresa, FrmPreaEstudiov2RefundicionToggleRequest request, string cod_garantia)
            => GuardarSeleccionRefundiciones(codEmpresa, new FrmPreaEstudiov2RefundicionesSeleccionRequest
            {
                cod_preanalisis = request.cod_preanalisis,
                operaciones = [request.id_solicitud],
                aplica = request.aplica,
                fecha_formaliza = request.fecha_formaliza
            }, cod_garantia, request.apl_mora);

        private ErrorDto<FrmPreaEstudiov2RefundicionesResponse> GuardarSeleccionRefundiciones(
            int codEmpresa, FrmPreaEstudiov2RefundicionesSeleccionRequest request, string garantia, bool? aplicarMora)
        {
            try
            {
                using var connection = DbHelper.OpenConnection(_portalDb, codEmpresa);
                return DbHelper.CreateOkResponse(RefundicionesPreaDB.GuardarSeleccion(
                    connection, request, garantia, aplicarMora));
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
    }
}
