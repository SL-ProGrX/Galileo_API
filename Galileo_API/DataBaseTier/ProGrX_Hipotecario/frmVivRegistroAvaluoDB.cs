using System.Data;
using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX_Hipotecario;
using Microsoft.Data.SqlClient;

namespace Galileo_API.DataBaseTier.ProGrX_Hipotecario
{
    public class FrmVivRegistroAvaluoDb
    {
        private readonly PortalDB _portalDb;

        public FrmVivRegistroAvaluoDb(IConfiguration config)
        {
            _portalDb = new PortalDB(config);
        }

        /// <summary>
        /// Obtiene el detalle funcional del formulario frmVivRegistroAvaluo.
        /// Replica fxTraerOperacionXIdGarantiaIng de VB6 usando spViv_Garantia_Consulta_Avaluo.
        /// </summary>
        public ErrorDto<FrmVivGarantiaAvaluoRegistroResponse?> Viv_GarantiaAvaluo_Obtener(
            int codEmpresa,
            FrmVivGarantiaAvaluoRegistroRequest request)
        {
            return DbHelper.WithConn(_portalDb, codEmpresa, cn => ConsultarAvaluo(cn, request));
        }

        public static FrmVivGarantiaAvaluoRegistroResponse? ConsultarAvaluo(
            SqlConnection cn, FrmVivGarantiaAvaluoRegistroRequest request)
        {
            const string query = @"
        EXEC dbo.spViv_Garantia_Consulta_Avaluo
            @TipoProfesional,
            @GarantiaId,
            @Operacion;";

            // El SP también actualiza ViviendaGarantia.Viaticos. Al consultar no se debe
            // persistir ese cambio, ni siquiera si falla la lectura del resultado.
            if (cn.State == ConnectionState.Closed)
                cn.Open();

            using var transaction = cn.BeginTransaction();
            try
            {
                return cn.QueryFirstOrDefault<FrmVivGarantiaAvaluoRegistroResponse>(
                    query, new
                    {
                        TipoProfesional = "I",
                        GarantiaId = request.id_garantia,
                        Operacion = request.numero_operacion
                    }, transaction);
            }
            finally
            {
                if (transaction.Connection is not null)
                    transaction.Rollback();
            }
        }

        /// <summary>
        /// Valida si la garantía ya tiene registro de avalúo definitivo.
        /// Replica fxValidaRegistroAvaluo de VB6.
        /// </summary>
        public ErrorDto<bool> Viv_GarantiaAvaluoRegistrado_Existe(
            int codEmpresa,
            long idGarantia)
        {
            const string query = @"
        SELECT
            CASE
                WHEN G.ValorConstruccion IS NULL THEN CAST(0 AS bit)
                ELSE CAST(1 AS bit)
            END AS existe
        FROM ViviendaGarantia AS G
        WHERE G.IdGarantia = @id_garantia;";

            return DbHelper.ExecuteSingleQuery(
                _portalDb,
                codEmpresa,
                query,
                false,
                new
                {
                    id_garantia = idGarantia
                }
            );
        }

        /// <summary>
        /// Actualiza montos individuales del registro de avalúo.
        /// Replica btnIngCambios_Click de VB6 usando spVivAvaluos_Cambios.
        /// </summary>
        public ErrorDto<FrmVivGarantiaAvaluoMontoCambiarResponse?> Viv_GarantiaAvaluoMonto_Guardar(
            int codEmpresa,
            FrmVivGarantiaAvaluoMontoCambiarRequest request)
        {
            return DbHelper.WithConn(_portalDb, codEmpresa, cn => CambiarMontoAvaluo(cn, request));
        }

        public static FrmVivGarantiaAvaluoMontoCambiarResponse? CambiarMontoAvaluo(
            SqlConnection cn, FrmVivGarantiaAvaluoMontoCambiarRequest request)
        {
            // spVivAvaluos_Cambios no valida ProfesionalCambios. Verificar el crédito
            // vinculado a la garantía, independientemente de lo mostrado en pantalla.
            const string query = @"
        IF NOT EXISTS (
            SELECT 1
            FROM dbo.ViviendaGarantia G
            LEFT JOIN dbo.REG_CREDITOS R ON R.ID_SOLICITUD = G.NumeroOperacion
            WHERE G.IdGarantia = @GarantiaId
              AND (ISNULL(G.NumeroOperacion, 0) = 0 OR
                   (R.ID_SOLICITUD IS NOT NULL AND ISNULL(R.Estado, 'T') = 'T'))
        )
        BEGIN
            SELECT 0 AS Pass, 'La garantía no permite modificar los montos de los profesionales.' AS Mensaje;
            RETURN;
        END
        EXEC dbo.spVivAvaluos_Cambios
            @GarantiaId,
            @TipoMov,
            @Monto,
            @Usuario;";

            string tipo = request.tipo.Trim();
            var resultado = cn.QueryFirstOrDefault<FrmVivGarantiaAvaluoMontoCambiarResponse>(
                query, new
                {
                    GarantiaId = request.id_garantia,
                    TipoMov = tipo,
                    Monto = request.monto,
                    Usuario = request.registro_usuario.Trim()
                });

            if (resultado?.pass == 1 && tipo == "Avaluo")
                resultado.mensaje = "Monto del avalúo actualizado correctamente.";

            return resultado;
        }

    }
}
