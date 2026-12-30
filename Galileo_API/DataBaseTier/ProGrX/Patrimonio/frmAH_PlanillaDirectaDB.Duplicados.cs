using System.Data;
using System.Globalization;
using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX;

namespace Galileo_API.DataBaseTier.ProGrX.Patrimonio
{
    /// <summary>
    /// Control de duplicidad de la planilla directa: compara cédula y monto de la carga
    /// contra lo ya aplicado, sin depender del número de comprobante. Lo ya aplicado está en
    /// ahorro_detallado y, para los casos enviados a fondos, en fnd_contratos_detalle.
    /// </summary>
    public partial class FrmAhPlanillaDirectaDB
    {
        private const int EsperaDuplicadosSegundos = 600;

        private const string SqlCargaUsuario = @"
    from SYS_CARGA_MASIVA_LOAD
    where TIPO = 'P'
      and PROCESO_ID = @ProcesoId
      and USUARIO = @Usuario
      and REF_03 = @Documento";

        private const string SqlMovimientos = @"
    select NCON as documento, CEDULA as cedula, MONTO as monto
    from ahorro_detallado
    where TCON = 'PLA'
    union all
    select f.Ncon, c.CEDULA, f.Monto
    from fnd_contratos_detalle f
    inner join FND_Contratos c on c.COD_OPERADORA = f.Cod_operadora
        and c.COD_PLAN = f.Cod_plan
        and c.COD_CONTRATO = f.Cod_Contrato
    where f.Tcon = 'PLA'";

        private const string SqlPlanillaDirectaVigente = @"
    from SIF_TRANSACCIONES t
    where t.TIPO_DOCUMENTO = 'PLA'
      and left(t.COD_TRANSACCION, 3) = 'PD_'
      and right(rtrim(t.COD_TRANSACCION), 4) = @Sufijo
      and t.Referencia_01 = @Institucion
      and t.ANULACION_FECHA is null
      and isnull(t.ESTADO, '') <> 'A'";

        /* Deja fuera de la carga las cédulas repetidas y lo ya aplicado en el mismo período,
           y lo registra en las inconsistencias del comprobante. Devuelve cuántas filas omitió. */
        private const string SqlOmitirRepetidos = @"
set nocount on;
declare @omitir table (linea varchar(20) primary key, motivo varchar(100));

insert into @omitir (linea, motivo)
select x.LLAVE_02, 'Omitido: cédula repetida en la carga'
from (
    select LLAVE_02,
        row_number() over (partition by LLAVE_01 order by try_cast(LLAVE_02 as int)) as veces" + SqlCargaUsuario + @"
) x
where x.veces > 1;

;with movimientos as (" + SqlMovimientos + @"
),
detalle as (
    select m.documento, m.cedula, sum(m.monto) as monto
    from movimientos m
    where m.documento in (select t.COD_TRANSACCION" + SqlPlanillaDirectaVigente + @"
          and t.Referencia_02 = @Periodo)
    group by m.documento, m.cedula
)
insert into @omitir (linea, motivo)
select c.LLAVE_02, left('Omitido: ya aplicado en ' + min(rtrim(d.documento)), 100)
from (
    select LLAVE_01, LLAVE_02, MONTO_01" + SqlCargaUsuario + @"
) c
inner join detalle d on d.cedula = c.LLAVE_01 and d.monto = c.MONTO_01
where c.LLAVE_02 not in (select linea from @omitir)
group by c.LLAVE_02;

insert into PAT_PLANILLA_INCO (DOCUMENTO, CEDULA, NOMBRE, MONTO, DETALLE, APLICA)
select @Documento, c.LLAVE_01, c.REF_01, c.MONTO_01, o.motivo, 0
from (
    select LLAVE_01, LLAVE_02, REF_01, MONTO_01" + SqlCargaUsuario + @"
) c
inner join @omitir o on o.linea = c.LLAVE_02;

delete" + SqlCargaUsuario + @"
      and LLAVE_02 in (select linea from @omitir);

select count(*) from @omitir;";

        private const string SqlCoincidencias = @"
;with carga as (
    select LLAVE_01 as cedula, sum(MONTO_01) as monto
    from SYS_CARGA_MASIVA_LOAD
    where TIPO = 'P'
      and PROCESO_ID = @ProcesoId
      and USUARIO = @Usuario
      and REF_03 = @Documento
    group by LLAVE_01
),
movimientos as (" + SqlMovimientos + @"
),
detalle as (
    select documento, cedula, sum(monto) as monto
    from movimientos
    where documento in @Documentos
    group by documento, cedula
)
select rtrim(c.cedula) as cedula, rtrim(d.documento) as documento
from carga c
inner join detalle d on d.cedula = c.cedula and d.monto = c.monto
order by c.cedula, d.documento;";

        private const string SqlCargaVigente = @"
select
    count(*) as total,
    isnull(sum(case when PROCESADO = 0 and REF_03 = @Documento then 1 else 0 end), 0) as pendientes
from SYS_CARGA_MASIVA_LOAD
where TIPO = 'P'
  and PROCESO_ID = @ProcesoId
  and USUARIO = @Usuario;";

        /* Candidatas: planillas directas vigentes de la institución y tipo de aporte que sean
           del mismo período o que tengan el mismo monto total (archivo repetido en otro período). */
        private const string SqlPlanillasAplicadas = @"
;with carga as (
    select LLAVE_01 as cedula, sum(MONTO_01) as monto
    from SYS_CARGA_MASIVA_LOAD
    where TIPO = 'P'
      and PROCESO_ID = @ProcesoId
      and USUARIO = @Usuario
      and REF_03 = @Documento
    group by LLAVE_01
),
aplicadas as (
    select
        t.COD_TRANSACCION as documento,
        t.Referencia_02 as periodo,
        t.REGISTRO_FECHA as fecha,
        cast(case when t.monto = (select sum(monto) from carga) then 1 else 0 end as bit) as mismo_monto" + SqlPlanillaDirectaVigente + @"
      and (t.Referencia_02 = @Periodo or t.monto = (select sum(monto) from carga))
),
movimientos as (" + SqlMovimientos + @"
),
detalle as (
    select a.documento, m.cedula, sum(m.monto) as monto
    from aplicadas a
    inner join movimientos m on m.documento = a.documento
    group by a.documento, m.cedula
)
select
    rtrim(a.documento) as documento,
    rtrim(a.periodo) as periodo,
    a.mismo_monto,
    count(d.cedula) as personas,
    count(c.cedula) as coincidentes
from aplicadas a
left join detalle d on d.documento = a.documento
left join carga c on c.cedula = d.cedula and c.monto = d.monto
group by a.documento, a.periodo, a.fecha, a.mismo_monto
order by a.fecha desc;";

        /// <summary>
        /// Indica si la carga actual repite planillas ya aplicadas.
        /// </summary>
        public ErrorDto<FrmAhPlanillaDirectaDuplicadosDto> Ah_PlanillaDirecta_Duplicados_Validar(
            int codEmpresa,
            FrmAhPlanillaDirectaProcesarRequest? request)
        {
            var response = new FrmAhPlanillaDirectaDuplicadosDto();

            if (request == null)
            {
                return DbHelper.CreateErrorResponse(MensajeSolicitudRequerida, -1, response);
            }

            var mensajeBase = Ah_PlanillaDirecta_ValidarRequestBase(
                request.cod_institucion,
                request.proceso,
                request.num_doc,
                request.registro_usuario);

            if (!string.IsNullOrWhiteSpace(mensajeBase))
            {
                return DbHelper.CreateErrorResponse(mensajeBase, -1, response);
            }

            try
            {
                using var conn = DbHelper.OpenConnection(_portalDb, codEmpresa);

                response = Ah_PlanillaDirecta_EvaluarDuplicados(conn, null, request);

                if (response.documentos.Count > 0)
                {
                    var parametros = new DynamicParameters(Ah_PlanillaDirecta_ParametrosDuplicados(request));
                    parametros.Add("Documentos", response.documentos);

                    response.coincidencias = conn.Query<FrmAhPlanillaDirectaCoincidenciaDto>(
                        SqlCoincidencias,
                        parametros,
                        commandTimeout: EsperaDuplicadosSegundos).ToList();
                }

                return DbHelper.CreateOkResponse(response);
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse(ex.Message, -1, response);
            }
        }

        /// <summary>
        /// Validaciones dentro de la transacción de aplicación. Devuelve el motivo del rechazo o null.
        /// </summary>
        private static string? Ah_PlanillaDirecta_ValidarAntesDeAplicar(
            IDbConnection conn,
            IDbTransaction transaction,
            FrmAhPlanillaDirectaProcesarRequest request)
        {
            // Serializa las aplicaciones: la segunda espera y ya ve lo que grabó la primera.
            const string sqlBloqueo = @"
declare @resultado int;
exec @resultado = sp_getapplock
    @Resource = 'PAT_PlanillaDirecta',
    @LockMode = 'Exclusive',
    @LockOwner = 'Transaction',
    @LockTimeout = 60000;
select @resultado;";

            if (conn.ExecuteScalar<int>(sqlBloqueo, transaction: transaction, commandTimeout: EsperaDuplicadosSegundos) < 0)
            {
                return "Otra planilla se está aplicando en este momento. Intente de nuevo en unos minutos.";
            }

            var (total, pendientes) = conn.QuerySingle<(int total, int pendientes)>(
                SqlCargaVigente,
                Ah_PlanillaDirecta_ParametrosDuplicados(request),
                transaction,
                EsperaDuplicadosSegundos);

            if (total == 0 || total != pendientes)
            {
                return "La carga ya fue aplicada o fue reemplazada por otra. Vuelva a cargar el archivo.";
            }

            var duplicados = Ah_PlanillaDirecta_EvaluarDuplicados(conn, transaction, request);

            if (duplicados.bloqueado
                || (duplicados.requiere_confirmacion && request.confirmar_coincidencias != true))
            {
                return duplicados.mensaje;
            }

            return null;
        }

        private static FrmAhPlanillaDirectaDuplicadosDto Ah_PlanillaDirecta_EvaluarDuplicados(
            IDbConnection conn,
            IDbTransaction? transaction,
            FrmAhPlanillaDirectaProcesarRequest request)
        {
            var periodo = request.proceso.ToString(CultureInfo.InvariantCulture);

            var repetidas = conn.Query<FrmAhPlanillaDirectaAplicadaDto>(
                    SqlPlanillasAplicadas,
                    Ah_PlanillaDirecta_ParametrosDuplicados(request),
                    transaction,
                    commandTimeout: EsperaDuplicadosSegundos)
                .Select(x => (planilla: x, mismoPeriodo: x.periodo == periodo, identica: Ah_PlanillaDirecta_EsIdentica(x)))
                .Where(x => x.mismoPeriodo || x.identica)
                .ToList();

            var bloqueado = repetidas.Exists(x => x.mismoPeriodo && x.planilla.coincidentes > 0);
            var requiereConfirmacion = !bloqueado && repetidas.Count > 0;
            var informadas = repetidas
                .Where(x => !bloqueado || (x.mismoPeriodo && x.planilla.coincidentes > 0))
                .ToList();

            return new FrmAhPlanillaDirectaDuplicadosDto
            {
                bloqueado = bloqueado,
                requiere_confirmacion = requiereConfirmacion,
                mensaje = Ah_PlanillaDirecta_Mensaje(bloqueado, requiereConfirmacion, informadas.Exists(x => x.mismoPeriodo)),
                documentos = informadas.Select(x => x.planilla.documento).ToList()
            };
        }

        private static bool Ah_PlanillaDirecta_EsIdentica(FrmAhPlanillaDirectaAplicadaDto planilla)
        {
            return planilla.mismo_monto
                && planilla.personas > 0
                && planilla.coincidentes == planilla.personas;
        }

        /// <summary>Resumen para el usuario; las planillas coincidentes se detallan en el Excel.</summary>
        private static string Ah_PlanillaDirecta_Mensaje(bool bloqueado, bool requiereConfirmacion, bool mismoPeriodo)
        {
            if (bloqueado)
            {
                return "La carga incluye información ya aplicada para la misma institución, período y tipo de aporte. Vuelva a cargar los archivos para omitirla.";
            }

            if (!requiereConfirmacion)
            {
                return string.Empty;
            }

            return mismoPeriodo
                ? "Ya existen planillas aplicadas para la misma institución, período y tipo de aporte."
                : "Esta información ya fue aplicada en otro período. Verifique que sea el archivo correcto.";
        }

        private static object Ah_PlanillaDirecta_ParametrosDuplicados(
            FrmAhPlanillaDirectaProcesarRequest request)
        {
            return Ah_PlanillaDirecta_ParametrosDuplicados(
                request.cod_institucion,
                request.proceso,
                request.tipo_aporte,
                request.num_doc,
                request.registro_usuario);
        }

        private static object Ah_PlanillaDirecta_ParametrosDuplicados(
            int codInstitucion,
            int proceso,
            string tipoAporte,
            string numDoc,
            string usuario)
        {
            var tipo = Ah_PlanillaDirecta_NormalizarTipoAporteProceso(tipoAporte);
            var periodo = proceso.ToString(CultureInfo.InvariantCulture);

            return new
            {
                Institucion = codInstitucion.ToString(CultureInfo.InvariantCulture),
                Periodo = periodo,
                ProcesoId = $"{tipo}.{periodo}",
                Sufijo = "_" + Ah_PlanillaDirecta_NormalizarTipoAporteComprobante(tipoAporte),
                Documento = numDoc.Trim(),
                Usuario = usuario.Trim()
            };
        }
    }
}
