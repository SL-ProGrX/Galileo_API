using Dapper;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX_EstudioCrd;

namespace Galileo_API.DataBaseTier.ProGrX_EstudioCrd
{
    public partial class FrmPreaEstudiov2DB
    {
        /// <summary>
        /// Consulta los créditos en tránsito del expediente (cancelados y por cobrar).
        /// Usa la misma vista previa que Resumen sin guardar el expediente.
        /// </summary>
        public ErrorDto<FrmPreaEstudiov2CreditosResponse> Prea_frmPreaEstudiov2_Creditos_Consultar(
            int codEmpresa,
            string cod_preanalisis)
        {
            var result = new ErrorDto<FrmPreaEstudiov2CreditosResponse>
            {
                Code = 0,
                Description = "Ok",
                Result = new FrmPreaEstudiov2CreditosResponse()
            };

            try
            {
                using var connection = _portalDb.CreateConnection(codEmpresa);

                result.Result = CuotasTransitoDB.Consultar(connection, cod_preanalisis).Detalle;
            }
            catch (Exception ex)
            {
                result.Code = -1;
                result.Description = ex.Message;
                result.Result = new FrmPreaEstudiov2CreditosResponse();
            }

            return result;
        }

        /// <summary>
        /// Registra una cuota en tránsito. Fiel a VB6 sbCreditos_Cuotas_Registra
        /// (frmPreaEstudiov2.frm línea ~15625): exec spCrdPreaRegistrarCreditosCuotasCxC
        /// '&lt;expediente&gt;', &lt;cuota&gt;, '&lt;tipo&gt;', '&lt;detalle&gt;'
        /// </summary>
        public ErrorDto<FrmPreaEstudiov2CreditosResponse> Prea_frmPreaEstudiov2_Creditos_Registrar(
            int codEmpresa,
            FrmPreaEstudiov2CreditoTransitoRegistrarRequest request)
        {
            try
            {
                using var connection = _portalDb.CreateConnection(codEmpresa);

                const string sql = "EXEC spCrdPreaRegistrarCreditosCuotasCxC @Expediente, @Cuota, @Tipo, @Detalle";
                connection.Execute(sql, new
                {
                    Expediente = request.cod_preanalisis.Trim(),
                    request.cuota,
                    request.tipo,
                    Detalle = (request.detalle ?? string.Empty).Trim()
                });
            }
            catch (Exception ex)
            {
                return new ErrorDto<FrmPreaEstudiov2CreditosResponse>
                {
                    Code = -1,
                    Description = ex.Message,
                    Result = new FrmPreaEstudiov2CreditosResponse()
                };
            }

            return Prea_frmPreaEstudiov2_Creditos_Consultar(codEmpresa, request.cod_preanalisis);
        }

        /// <summary>
        /// Elimina las cuotas manuales del tipo indicado.
        /// </summary>
        public ErrorDto<FrmPreaEstudiov2CreditosResponse> Prea_frmPreaEstudiov2_Creditos_Borrar(
            int codEmpresa,
            FrmPreaEstudiov2CreditoTransitoBorrarRequest request)
        {
            try
            {
                using var connection = _portalDb.CreateConnection(codEmpresa);

                CuotasTransitoDB.Eliminar(connection, request.cod_preanalisis, request.tipo, null);
            }
            catch (Exception ex)
            {
                return new ErrorDto<FrmPreaEstudiov2CreditosResponse>
                {
                    Code = -1,
                    Description = ex.Message,
                    Result = new FrmPreaEstudiov2CreditosResponse()
                };
            }

            return Prea_frmPreaEstudiov2_Creditos_Consultar(codEmpresa, request.cod_preanalisis);
        }

        /// <summary>
        /// Elimina UNA cuota en tránsito por su id_solicitud (borrado individual de fila,
        /// complemento del borrado grupal de VB6 para el patrón de tabla editable).
        /// Parámetros: id_solicitud y expediente; consulta parametrizada.
        /// </summary>
        public ErrorDto<FrmPreaEstudiov2CreditosResponse> Prea_frmPreaEstudiov2_Creditos_BorrarFila(
            int codEmpresa,
            FrmPreaEstudiov2CreditoTransitoBorrarFilaRequest request)
        {
            try
            {
                using var connection = _portalDb.CreateConnection(codEmpresa);

                CuotasTransitoDB.Eliminar(connection, request.cod_preanalisis, null, request.id_solicitud);
            }
            catch (Exception ex)
            {
                return new ErrorDto<FrmPreaEstudiov2CreditosResponse>
                {
                    Code = -1,
                    Description = ex.Message,
                    Result = new FrmPreaEstudiov2CreditosResponse()
                };
            }

            return Prea_frmPreaEstudiov2_Creditos_Consultar(codEmpresa, request.cod_preanalisis);
        }
    }
}
