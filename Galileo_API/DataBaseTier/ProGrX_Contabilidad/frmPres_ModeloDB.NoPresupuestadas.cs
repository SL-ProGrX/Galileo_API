using Dapper;
using Galileo.Models.ERROR;
using Galileo.Models.PRES;
using System.Data;

namespace Galileo.DataBaseTier
{
    /// <summary>
    /// Cuentas de ingresos y gastos con movimiento en el período fiscal del modelo que no están
    /// presupuestadas (cuenta, unidad y centro de costo). Se agregan en cero para monitorearlas.
    /// </summary>
    public partial class FrmPresModeloDb
    {
        private const string SqlCuentasNoPresupuestadas = @"
with periodo as (
    select c.INICIO_ANIO * 100 + c.INICIO_MES as desde, c.CORTE_ANIO * 100 + c.CORTE_MES as hasta
    from PRES_MODELOS p
    inner join CNTX_CIERRES c on c.COD_CONTABILIDAD = p.COD_CONTABILIDAD and c.ID_CIERRE = p.ID_CIERRE
    where p.COD_CONTABILIDAD = @CodContab and p.COD_MODELO = @CodModelo and p.ESTADO in ('P', 'A')
),
pendientes as (
    select m.COD_CUENTA, m.COD_UNIDAD, m.COD_CENTRO_COSTO,
        sum(isnull(m.TOTAL_DEBITOS, 0) + isnull(m.TOTAL_CREDITOS, 0)) as monto
    from CNTX_MOV_CUENTAS_DETALLADO m
    inner join periodo r on m.ANIO * 100 + m.MES between r.desde and r.hasta
    where m.COD_CONTABILIDAD = @CodContab
      and (m.TOTAL_DEBITOS <> 0 or m.TOTAL_CREDITOS <> 0)
      and not exists (select 1 from PRES_PRESUPUESTO x
          where x.COD_CONTABILIDAD = m.COD_CONTABILIDAD and x.COD_MODELO = @CodModelo
            and x.COD_CUENTA = m.COD_CUENTA and x.COD_UNIDAD = m.COD_UNIDAD
            and x.COD_CENTRO_COSTO = m.COD_CENTRO_COSTO)
    group by m.COD_CUENTA, m.COD_UNIDAD, m.COD_CENTRO_COSTO
)
select
    rtrim(c.COD_CUENTA) as cod_cuenta,
    rtrim(c.COD_CUENTA_MASK) as cuenta,
    rtrim(c.DESCRIPCION) as descripcion,
    rtrim(d.COD_UNIDAD) as cod_unidad,
    rtrim(isnull(u.DESCRIPCION, '')) as unidad,
    rtrim(d.COD_CENTRO_COSTO) as cod_centro_costo,
    rtrim(isnull(cc.DESCRIPCION, '')) as centro_costo,
    d.monto
from pendientes d
inner join CNTX_CUENTAS c on c.COD_CONTABILIDAD = @CodContab and c.COD_CUENTA = d.COD_CUENTA
    and c.ACEPTA_MOVIMIENTOS = 1
inner join CNTX_TIPOS_CUENTAS t on t.COD_CONTABILIDAD = c.COD_CONTABILIDAD and t.TIPO_CUENTA = c.TIPO_CUENTA
    and t.CLASIFICACION in ('I', 'G')
left join CNTX_UNIDADES u on u.COD_CONTABILIDAD = @CodContab and u.COD_UNIDAD = d.COD_UNIDAD
left join CNTX_CENTRO_COSTOS cc on cc.COD_CONTABILIDAD = @CodContab and cc.COD_CENTRO_COSTO = d.COD_CENTRO_COSTO
order by c.COD_CUENTA, d.COD_UNIDAD, d.COD_CENTRO_COSTO;";

        private const int EsperaNoPresupuestadasSegundos = 600;

        public ErrorDto<List<PresModeloCuentaNoPresupuestada>> Pres_Modelo_NoPresupuestadas_Obtener(
            int codEmpresa,
            int codContab,
            string codModelo)
        {
            var response = new List<PresModeloCuentaNoPresupuestada>();

            try
            {
                using var connection = CreateConnection(codEmpresa);
                response = connection.Query<PresModeloCuentaNoPresupuestada>(
                    SqlCuentasNoPresupuestadas,
                    new { CodContab = codContab, CodModelo = codModelo },
                    commandTimeout: EsperaNoPresupuestadasSegundos).ToList();

                return DbHelper.CreateOkResponse(response);
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse(ex.Message, -1, response);
            }
        }

        public ErrorDto Pres_Modelo_NoPresupuestadas_Importar(
            int codEmpresa,
            PresModeloNoPresupuestadasRequest request)
        {
            var response = new ErrorDto { Code = 0 };

            try
            {
                using var connection = CreateConnection(codEmpresa);
                connection.Open();
                using var transaction = connection.BeginTransaction();

                var elegidas = request.Cuentas
                    .Select(x => (x.Cod_Cuenta, x.Cod_Unidad, x.Cod_Centro_Costo))
                    .ToHashSet();

                // Solo se crea lo que sigue pendiente: el pedido no puede tocar cuentas ya presupuestadas.
                var porCrear = connection.Query<PresModeloCuentaNoPresupuestada>(
                        SqlCuentasNoPresupuestadas,
                        new { CodContab = request.Cod_Contabilidad, CodModelo = request.Cod_Modelo },
                        transaction,
                        commandTimeout: EsperaNoPresupuestadasSegundos)
                    .Where(x => elegidas.Contains((x.cod_cuenta, x.cod_unidad, x.cod_centro_costo)))
                    .ToList();

                foreach (var cuenta in porCrear)
                {
                    connection.Execute(
                        "[spPres_PresupuestoInicialCrea]",
                        new
                        {
                            COD_MODELO = request.Cod_Modelo,
                            COD_CONTA = request.Cod_Contabilidad,
                            COD_UNIDAD = cuenta.cod_unidad,
                            CENTRO_COSTO = cuenta.cod_centro_costo,
                            COD_CUENTA = cuenta.cod_cuenta,
                            CIERRE = 0,
                            USER = request.Usuario
                        },
                        transaction,
                        EsperaNoPresupuestadasSegundos,
                        CommandType.StoredProcedure);
                }

                transaction.Commit();
                response.Description = $"Se agregaron en cero {porCrear.Count} cuentas al presupuesto.";
            }
            catch (Exception ex)
            {
                response.Code = -1;
                response.Description = "Pres_Modelo_NoPresupuestadas_Importar: " + ex.Message;
            }

            return response;
        }
    }
}
