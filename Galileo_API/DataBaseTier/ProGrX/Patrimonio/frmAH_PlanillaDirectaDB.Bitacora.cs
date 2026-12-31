using System.Data;
using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX;

namespace Galileo_API.DataBaseTier.ProGrX.Patrimonio
{
    /// <summary>
    /// Bitácora de la planilla directa (PAT_PLANILLA_LOG): quién aplicó cada comprobante y
    /// quién autorizó aplicar una planilla adicional de la misma institución, período y tipo.
    /// </summary>
    public partial class FrmAhPlanillaDirectaDB
    {
        /// <summary>
        /// Obtiene la bitácora de un período, de todas las instituciones y tipos de ahorro.
        /// </summary>
        public ErrorDto<List<FrmAhPlanillaDirectaBitacoraDto>> Ah_PlanillaDirecta_Bitacora_Obtener(
            int codEmpresa,
            int proceso)
        {
            const string sql = @"
select
    rtrim(l.DOCUMENTO) as documento,
    case l.TIPO when 'O' then 'Obrero' when 'P' then 'Patronal' when 'C' then 'Capitalización' else rtrim(l.TIPO) end as tipo_aporte,
    l.EXITO_CASOS as casos,
    l.EXITO_MONTO as monto,
    l.REGISTRO_FECHA as fecha_carga,
    rtrim(l.REGISTRO_USUARIO) as usuario_carga,
    isnull(l.PROCESA_FECHA, t.REGISTRO_FECHA) as fecha_aplica,
    rtrim(isnull(l.PROCESA_USUARIO, t.REGISTRO_USUARIO)) as usuario_aplica,
    rtrim(l.NOTAS) as notas
from PAT_PLANILLA_LOG l
left join SIF_TRANSACCIONES t on t.TIPO_DOCUMENTO = 'PLA'
    and t.COD_TRANSACCION = l.DOCUMENTO
where l.FECHA_PROCESO = @Proceso
order by l.REGISTRO_FECHA desc;";

            var response = new List<FrmAhPlanillaDirectaBitacoraDto>();

            try
            {
                using var conn = DbHelper.OpenConnection(_portalDb, codEmpresa);
                response = conn.Query<FrmAhPlanillaDirectaBitacoraDto>(sql, new { Proceso = proceso }).ToList();

                return DbHelper.CreateOkResponse(response);
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse(ex.Message, -1, response);
            }
        }

        private static void Ah_PlanillaDirecta_Bitacora_Registrar(
            IDbConnection conn,
            IDbTransaction transaction,
            FrmAhPlanillaDirectaProcesarRequest request,
            bool autorizada)
        {
            const string sql = @"
update PAT_PLANILLA_LOG
set PROCESA_FECHA = dbo.MyGetdate(),
    PROCESA_USUARIO = @Usuario,
    NOTAS = case when @Autorizada = 1 then @Nota else NOTAS end
where DOCUMENTO = @Documento;";

            var usuario = request.registro_usuario.Trim();

            conn.Execute(
                sql,
                new
                {
                    Documento = request.num_doc.Trim(),
                    Usuario = usuario,
                    Autorizada = autorizada,
                    Nota = $"Se autoriza la aplicación de una planilla ya cargada en el período. Autoriza: {usuario}"
                },
                transaction);
        }
    }
}
