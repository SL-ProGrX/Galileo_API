using Galileo.DataBaseTier;
using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX.Creditos;

namespace Galileo_API.DataBaseTier.ProGrX.Creditos
{
    public partial class FrmCrPolizasRegistroDb
    {
        /// <summary>
        /// Obtiene las polizas configuradas.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <returns></returns>
        public ErrorDto<List<CrPolizasRegistroPolizaLineaItem>> CrPolizasRegistro_PolizaLinea_Obtener(int codEmpresa)
        {
            const string sql = @"
            select
                rtrim(cod_poliza) as item,
                rtrim(descripcion) as descripcion,
                isnull(integra_plan_pagos, 0) as integra_plan_pagos
            from CRD_CATALOGO_POLIZAS
            order by descripcion;";

            return DbHelper.ExecuteListQuery<CrPolizasRegistroPolizaLineaItem>(
                _portalDb,
                codEmpresa,
                sql);
        }

        /// <summary>
        /// Obtiene la operacion anterior o siguiente segun navegacion del formulario.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="operacion"></param>
        /// <param name="direccion"></param>
        /// <returns></returns>
        public ErrorDto<int> CrPolizasRegistro_Operacion_Navegar_Obtener(
            int codEmpresa,
            int operacion,
            int direccion)
        {
            if (operacion <= 0)
            {
                return CrPolizasRegistro_OperacionRequerida(0);
            }

            if (direccion != 1 && direccion != -1)
            {
                return DbHelper.CreateErrorResponse(
                    "La direccion de navegacion no es valida.",
                    -2,
                    0);
            }

            string comparador = direccion == 1 ? ">" : "<";
            string orden = direccion == 1 ? "asc" : "desc";

            string sql = $@"
            select top 1
                R.id_solicitud
            from reg_creditos R
            inner join catalogo C
                on R.codigo = C.codigo
            where (C.retencion = 'N' or C.poliza = 'N')
              and R.id_solicitud {comparador} @Operacion
            order by R.id_solicitud {orden};";

            var resp = DbHelper.ExecuteSingleQuery<int>(
                _portalDb,
                codEmpresa,
                sql,
                0,
                new { Operacion = operacion });

            if (resp.Code != 0)
            {
                return DbHelper.CreateErrorResponse(
                    resp.Description ?? "No fue posible navegar la operacion.",
                    resp.Code.GetValueOrDefault(-1),
                    0);
            }

            if (resp.Result <= 0)
            {
                return DbHelper.CreateErrorResponse(
                    "No se encontro otra operacion para navegar.",
                    -2,
                    0);
            }

            return DbHelper.CreateOkResponse(resp.Result);
        }

        /// <summary>
        /// Carga la operacion madre.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="operacion"></param>
        /// <returns></returns>
        public ErrorDto<CrPolizasRegistroOperacionData> CrPolizasRegistro_Operacion_Obtener(
            int codEmpresa,
            int operacion)
        {
            if (operacion <= 0)
            {
                return DbHelper.CreateErrorResponse(
                    "Debe indicar la operaci&oacute;n.",
                    -2,
                    new CrPolizasRegistroOperacionData());
            }

            const string sql = @"
                select top 1
                    R.id_solicitud,
                    R.cedula,
                    S.nombre,
                    R.codigo,
                    C.descripcion
                from reg_creditos R
                inner join socios S on R.cedula = S.cedula
                inner join catalogo C on R.codigo = C.codigo
                where R.id_solicitud = @Operacion
                  and R.estado in ('A', 'C')
                  and (C.retencion = 'N' or C.poliza = 'N');";

            var resp = DbHelper.ExecuteSingleQuery<CrPolizasRegistroOperacionBase>(
                _portalDb,
                codEmpresa,
                sql,
                null,
                new { Operacion = operacion });

            if (resp.Code != 0)
            {
                return DbHelper.CreateErrorResponse(
                    resp.Description ?? "No fue posible cargar la operacion.",
                    resp.Code.GetValueOrDefault(-1),
                    new CrPolizasRegistroOperacionData());
            }

            if (resp.Result is null)
            {
                return DbHelper.CreateErrorResponse(
                    "No se encontr&oacute; la operaci&oacute;n o no aplica para p&oacute;lizas.",
                    -2,
                    new CrPolizasRegistroOperacionData());
            }

            return DbHelper.CreateOkResponse(new CrPolizasRegistroOperacionData
            {
                operacion = resp.Result.id_solicitud,
                cedula = resp.Result.cedula,
                nombre = resp.Result.nombre,
                codigo = resp.Result.codigo,
                descripcion = resp.Result.descripcion
            });
        }

        /// <summary>
        /// Lista las polizas registradas para una operacion.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="operacion"></param>
        /// <returns></returns>
        public ErrorDto<List<CrPolizasRegistroListadoItem>> CrPolizasRegistro_Lista_Obtener(
            int codEmpresa,
            int operacion)
        {
            if (operacion <= 0)
            {
                return CrPolizasRegistro_OperacionRequerida(new List<CrPolizasRegistroListadoItem>());
            }

            const string sql = @"
            select
                Pol.id_solicitud,
                Pol.num_poliza,
                rtrim(Pol.cod_poliza) as cod_poliza,
                rtrim(Cat.descripcion) as poliza_descripcion,
                case when isnull(Cat.integra_plan_pagos, 0) = 1
                    then 'Integrado' else 'Retencion'
                end as integra_plan_pagos,
                -- VB6 sbCargaOperacion: la retención toma el estado y la cuota de reg_creditos.
                case when isnull(Cat.integra_plan_pagos, 0) = 1
                    then case when Pol.estado = 'A' then 'Activa' else 'Inactiva' end
                    else case when isnull(Reg.estado, 'A') = 'A' then 'Activa' else 'Cancelada' end
                end as estado,
                case when isnull(Cat.integra_plan_pagos, 0) = 1
                    then Pol.cuota else isnull(Reg.cuota, 0)
                end as cuota,
                Pol.monto,
                isnull(Pol.id_solicitud_poliza, 0) as id_solicitud_poliza,
                Vinculos.creditos_vinculados,
                Vinculos.creditos_activos,
                isnull(Vinculos.operaciones_vinculadas, '') as operaciones_vinculadas 
            from CRD_OPERACION_POLIZAS Pol
            inner join CRD_CATALOGO_POLIZAS Cat
                on Pol.cod_poliza = Cat.cod_poliza
            left join reg_creditos Reg
                on Pol.id_solicitud_poliza = Reg.id_solicitud
            cross apply (
                select
                    count(distinct C.id_solicitud) as creditos_vinculados,
                    count(distinct case when C.estado = 'A' then C.id_solicitud end)
                        as creditos_activos,
                    isnull(stuff((
                        select ', ' + convert(varchar(20), Vinculado.id_solicitud)
                        from dbo.CRD_OPERACION_POLIZAS PV
                        inner join dbo.REG_CREDITOS Vinculado
                            on Vinculado.id_solicitud = PV.id_solicitud
                        where PV.id_solicitud_poliza = Pol.id_solicitud_poliza
                          and Pol.id_solicitud_poliza > 0
                          and (
                              Pol.cod_poliza = 'PIV1'
                              or ltrim(rtrim(Cat.descripcion)) collate Latin1_General_100_CI_AI in (
                                  'Poliza de Incendio Comercial',
                                  'Poliza Incendio Comercial',
                                  'Incendio Comercial'
                              )
                          )
                        group by Vinculado.id_solicitud
                        order by Vinculado.id_solicitud
                        for xml path(''), type
                    ).value('.', 'nvarchar(max)'), 1, 2, ''), '') as operaciones_vinculadas
                from dbo.CRD_OPERACION_POLIZAS P
                inner join dbo.REG_CREDITOS C
                    on C.id_solicitud = P.id_solicitud
                where P.id_solicitud_poliza = Pol.id_solicitud_poliza
                  and Pol.id_solicitud_poliza > 0
                  and (
                      Pol.cod_poliza = 'PIV1'
                      or ltrim(rtrim(Cat.descripcion)) collate Latin1_General_100_CI_AI in (
                          'Poliza de Incendio Comercial',
                          'Poliza Incendio Comercial',
                          'Incendio Comercial'
                      )
                  )
            ) Vinculos
            where Pol.id_solicitud = @Operacion
            order by Pol.num_poliza;";

            var resp = DbHelper.ExecuteListQuery<CrPolizasRegistroListaBase>(
                _portalDb,
                codEmpresa,
                sql,
                new { Operacion = operacion });

            if (resp.Code != 0)
            {
                return DbHelper.CreateErrorResponse(
                    resp.Description ?? "No fue posible obtener la lista de polizas.",
                    resp.Code.GetValueOrDefault(-1),
                    new List<CrPolizasRegistroListadoItem>());
            }

            List<CrPolizasRegistroListadoItem> result = (resp.Result ?? new())
                .Select(x => new CrPolizasRegistroListadoItem
                {
                    id_solicitud = x.id_solicitud,
                    num_poliza = x.num_poliza,
                    cod_poliza = x.cod_poliza,
                    poliza_descripcion = x.poliza_descripcion,
                    tipo_registro = x.integra_plan_pagos,
                    estado = x.estado,
                    cuota = x.cuota,
                    monto = x.monto,
                    id_solicitud_poliza = x.id_solicitud_poliza,
                    creditos_vinculados = x.creditos_vinculados,
                    creditos_activos = x.creditos_activos,
                    operaciones_vinculadas = x.operaciones_vinculadas
                })
                .ToList();

            return DbHelper.CreateOkResponse(result);
        }

        /// <summary>
        /// Carga el detalle general de una poliza.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="operacion"></param>
        /// <param name="num_poliza"></param>
        /// <returns></returns>
        public ErrorDto<CrPolizasRegistroFormData> CrPolizasRegistro_Detalle_Obtener(
            int codEmpresa,
            int operacion,
            int num_poliza)
        {
            if (operacion <= 0 || num_poliza <= 0)
            {
                return CrPolizasRegistro_OperacionPolizaRequerida(new CrPolizasRegistroFormData());
            }

            var integradaResp = CrPolizasRegistro_PolizaIntegrada_Obtener(codEmpresa, operacion, num_poliza);
            if (integradaResp.Code != 0)
            {
                return DbHelper.CreateErrorResponse(
                    integradaResp.Description ?? "No fue posible cargar el detalle de la poliza.",
                    integradaResp.Code.GetValueOrDefault(-1),
                    new CrPolizasRegistroFormData());
            }

            if (integradaResp.Result is not null)
            {
                return DbHelper.CreateOkResponse(CrPolizasRegistro_DetalleIntegrada_Crear(integradaResp.Result, num_poliza));
            }

            var detalleResp = CrPolizasRegistro_DetalleBase_Obtener(codEmpresa, operacion, num_poliza);
            if (detalleResp.Code != 0)
            {
                return DbHelper.CreateErrorResponse(
                    detalleResp.Description ?? "No fue posible cargar el detalle de la poliza.",
                    detalleResp.Code.GetValueOrDefault(-1),
                    new CrPolizasRegistroFormData());
            }

            if (detalleResp.Result is null)
            {
                return DbHelper.CreateErrorResponse(
                    "No se encontr&oacute; detalle de la p&oacute;liza seleccionada.",
                    0,
                    new CrPolizasRegistroFormData());
            }

            var complementoResp = CrPolizasRegistro_DetalleComplemento_Obtener(codEmpresa, detalleResp.Result);
            if (complementoResp.Code != 0 || complementoResp.Result is null)
            {
                return DbHelper.CreateErrorResponse(
                    complementoResp.Description ?? "No fue posible cargar la informaci&oacute;n complementaria de la p&oacute;liza.",
                    complementoResp.Code.GetValueOrDefault(-1),
                    new CrPolizasRegistroFormData());
            }

            return DbHelper.CreateOkResponse(
                CrPolizasRegistro_DetalleForm_Crear(
                    detalleResp.Result,
                    num_poliza,
                    complementoResp.Result));
        }

        /// <summary>
        /// Datos de una poliza integrada al plan de pagos (VB6 sbPolizaPlanCarga): salen de CRD_OPERACION_POLIZAS, sin reg_creditos.
        /// </summary>
        private ErrorDto<CrPolizasRegistroDetalleBase?> CrPolizasRegistro_PolizaIntegrada_Obtener(
            int codEmpresa,
            int operacion,
            int numPoliza)
        {
            const string sql = @"
            select top 1
                rtrim(Pol.cod_poliza) as cod_poliza,
                rtrim(Cat.descripcion) as poliza_descripcion,
                isnull(Pol.estado, '') as estado,
                isnull(Pol.num_contrato, '') as num_contrato,
                isnull(Pol.monto, 0) as monto,
                isnull(Pol.cuota, 0) as cuota,
                isnull(Pol.pago_monto, 0) as pago_monto,
                isnull(Pol.cuota_rst_plan, 0) as cuota_rst_plan,
                isnull(Pol.deduce_plazo_credito, 0) as deduce_plazo_credito,
                Pol.pago_fecha,
                Pol.cobertura_inicio,
                Pol.cobertura_vence,
                isnull(Pol.pago_frecuencia, 'M') as pago_frecuencia,
                isnull(Pol.num_seq_inicio, 0) as num_seq_inicio,
                isnull(Pol.num_ctas_deduce, 0) as num_ctas_deduce,
                Pol.recaudado_corte,
                isnull(Pol.recaudado_saldo, 0) as recaudado_saldo,
                isnull(Pol.pago_saldo, 0) as pago_saldo,
                isnull(Pol.id_solicitud_poliza, 0) as id_solicitud_poliza
            from CRD_OPERACION_POLIZAS Pol
            inner join CRD_CATALOGO_POLIZAS Cat
                on Pol.cod_poliza = Cat.cod_poliza
            where Pol.id_solicitud = @Operacion
              and Pol.num_poliza = @NumPoliza
              and isnull(Cat.integra_plan_pagos, 0) = 1;";

            return DbHelper.ExecuteSingleQuery<CrPolizasRegistroDetalleBase>(
                _portalDb,
                codEmpresa,
                sql,
                null,
                new
                {
                    Operacion = operacion,
                    NumPoliza = numPoliza
                });
        }

        private static CrPolizasRegistroFormData CrPolizasRegistro_DetalleIntegrada_Crear(
            CrPolizasRegistroDetalleBase detalle,
            int numPoliza)
        {
            // VB6 sbPolizaPlanCarga: num de pagos fijo en 1; no hay datos de retencion ni primer deduccion.
            var complemento = new CrPolizasRegistroDetalleComplementoData
            {
                poliza_pagos_num = 1,
                poliza_cobertura_meses = CrPolizasRegistro_CoberturaMeses_Obtener(detalle)
            };

            return CrPolizasRegistro_DetalleForm_Crear(detalle, numPoliza, complemento);
        }

        private ErrorDto<CrPolizasRegistroDetalleBase?> CrPolizasRegistro_DetalleBase_Obtener(
            int codEmpresa,
            int operacion,
            int numPoliza)
        {
            const string sql = @"
            select top 1
                rtrim(Pol.cod_poliza) as cod_poliza,
                rtrim(Cat.descripcion) as poliza_descripcion,
                isnull(Pol.estado, '') as estado,
                isnull(Pol.num_contrato, '') as num_contrato,
                isnull(Pol.monto, 0) as monto,
                isnull(Pol.cuota, 0) as cuota,
                isnull(Pol.pago_monto, 0) as pago_monto,
                isnull(Pol.cuota_rst_plan, 0) as cuota_rst_plan,
                isnull(Pol.deduce_plazo_credito, 0) as deduce_plazo_credito,
                Pol.pago_fecha,
                Pol.cobertura_inicio,
                Pol.cobertura_vence,
                isnull(Pol.pago_frecuencia, 'M') as pago_frecuencia,
                isnull(Pol.num_seq_inicio, 0) as num_seq_inicio,
                isnull(Pol.num_ctas_deduce, 0) as num_ctas_deduce,
                Pol.recaudado_corte,
                isnull(Pol.recaudado_saldo, 0) as recaudado_saldo,
                isnull(Pol.pago_saldo, 0) as pago_saldo,
                isnull(Pol.id_solicitud_poliza, 0) as id_solicitud_poliza,
                rtrim(isnull(Reg.estado, '')) as reg_estado,
                rtrim(isnull(Reg.codigo, '')) as codigo,
                isnull(Reg.cod_destino, 0) as cod_destino,
                rtrim(isnull(Cd.descripcion, '')) as destino,
                rtrim(isnull(Reg.garantia, '')) as garantia_codigo,
                rtrim(isnull(Gt.descripcion, '')) as garantia,
                isnull(Reg.documento_referido, '') as documento,
                isnull(Reg.plazo, 0) as plazo,
                isnull(Reg.cuota, 0) as monto_base,
                isnull(Reg.observacion, '') as observacion,
                Reg.fechaforp,
                isnull(Reg.amortiza, 0) as pagado,
                isnull(Reg.cuotas_planilla, 0) + isnull(Reg.cuotas_directas, 0) as plazo_transcurrido,
                cast(Reg.prideduc as int) as prideduc
            from reg_creditos Reg
            inner join catalogo C
                on Reg.codigo = C.codigo
            inner join CRD_OPERACION_POLIZAS Pol
                on Reg.id_solicitud = Pol.id_solicitud_poliza
            inner join CRD_CATALOGO_POLIZAS Cat
                on Pol.cod_poliza = Cat.cod_poliza
            left join CRD_GARANTIA_TIPOS Gt
                on Reg.garantia = Gt.garantia
            left join CATALOGO_DESTINOS Cd
                on Reg.cod_destino = Cd.cod_destino
            where Reg.estado in ('A', 'C')
              and C.poliza = 'S'
              and Pol.id_solicitud = @Operacion
              and Pol.num_poliza = @NumPoliza;";

            return DbHelper.ExecuteSingleQuery<CrPolizasRegistroDetalleBase>(
                _portalDb,
                codEmpresa,
                sql,
                null,
                new
                {
                    Operacion = operacion,
                    NumPoliza = numPoliza
                });
        }

        private ErrorDto<CrPolizasRegistroDetalleComplementoData> CrPolizasRegistro_DetalleComplemento_Obtener(
            int codEmpresa,
            CrPolizasRegistroDetalleBase detalle)
        {
            var destinosResp = CrPolizasRegistro_Destinos_Obtener(codEmpresa, detalle.codigo);
            if (destinosResp.Code != 0)
            {
                return DbHelper.CreateErrorResponse(
                    destinosResp.Description ?? "No fue posible cargar los destinos de la poliza.",
                    destinosResp.Code.GetValueOrDefault(-1),
                    new CrPolizasRegistroDetalleComplementoData());
            }

            var garantiasResp = CrPolizasRegistro_Garantias_Obtener(codEmpresa, detalle.codigo);
            if (garantiasResp.Code != 0)
            {
                return DbHelper.CreateErrorResponse(
                    garantiasResp.Description ?? "No fue posible cargar las garantias de la poliza.",
                    garantiasResp.Code.GetValueOrDefault(-1),
                    new CrPolizasRegistroDetalleComplementoData());
            }

            int priDeduc = detalle.prideduc ?? 0;
            if (priDeduc <= 0)
            {
                priDeduc = Convert.ToInt32(_seguimientoDb.fxPrimerDeduccion(codEmpresa));
            }

            decimal proyectado = detalle.plazo >= 999
                ? detalle.monto_base
                : detalle.monto_base * detalle.plazo;

            decimal pendiente = detalle.plazo >= 999
                ? detalle.monto_base
                : proyectado - detalle.pagado;

            int polizaPagosNum = CrPolizasRegistro_PolizaPagosNum_Obtener(detalle);
            int polizaCoberturaMeses = CrPolizasRegistro_CoberturaMeses_Obtener(detalle);

            return DbHelper.CreateOkResponse(new CrPolizasRegistroDetalleComplementoData
            {
                destinos = destinosResp.Result ?? new(),
                garantias = garantiasResp.Result ?? new(),
                pri_deduc = priDeduc,
                proyectado = proyectado,
                pendiente = pendiente,
                poliza_pagos_num = polizaPagosNum,
                poliza_cobertura_meses = polizaCoberturaMeses
            });
        }

        private static int CrPolizasRegistro_PolizaPagosNum_Obtener(CrPolizasRegistroDetalleBase detalle)
        {
            if (!detalle.pago_fecha.HasValue || !detalle.cobertura_vence.HasValue)
            {
                return 0;
            }

            int divisorFrecuencia = CrPolizasRegistro_FrecuenciaPagosDivisor_Obtener(
                MapearFrecuencia(detalle.pago_frecuencia));

            int mesesVigenciaPago = CrPolizasRegistro_DiferenciaMeses_Obtener(
                detalle.pago_fecha.Value,
                detalle.cobertura_vence.Value) + 1;

            if (mesesVigenciaPago <= 0)
            {
                mesesVigenciaPago = 1;
            }

            int polizaPagosNum = mesesVigenciaPago / divisorFrecuencia;
            return polizaPagosNum <= 0 ? 1 : polizaPagosNum;
        }

        private static int CrPolizasRegistro_CoberturaMeses_Obtener(CrPolizasRegistroDetalleBase detalle)
        {
            if (!detalle.cobertura_inicio.HasValue || !detalle.cobertura_vence.HasValue)
            {
                return 0;
            }

            return ((detalle.cobertura_vence.Value.Year - detalle.cobertura_inicio.Value.Year) * 12)
                + detalle.cobertura_vence.Value.Month
                - detalle.cobertura_inicio.Value.Month
                + 1;
        }

        private static CrPolizasRegistroFormData CrPolizasRegistro_DetalleForm_Crear(
            CrPolizasRegistroDetalleBase detalle,
            int numPoliza,
            CrPolizasRegistroDetalleComplementoData complemento)
        {
            return new CrPolizasRegistroFormData
            {
                poliza_linea = detalle.cod_poliza,
                poliza_id = numPoliza,
                poliza_contrato = detalle.num_contrato,
                poliza_estado = detalle.estado == "A" ? "Activa" : "Inactiva",
                poliza_monto = detalle.monto,
                poliza_cuota = detalle.cuota,
                poliza_pago_monto = detalle.pago_monto,
                poliza_cuota_resto_plazo = detalle.cuota_rst_plan,
                poliza_plazo_credito = detalle.deduce_plazo_credito == 1,
                poliza_fecha_pago = detalle.pago_fecha,
                poliza_cobertura_inicio = detalle.cobertura_inicio,
                poliza_cobertura_corte = detalle.cobertura_vence,
                poliza_pago_frecuencia = MapearFrecuencia(detalle.pago_frecuencia),
                poliza_ctas_deduce = detalle.num_ctas_deduce,
                poliza_pagos_num = complemento.poliza_pagos_num,
                poliza_cobertura_meses = complemento.poliza_cobertura_meses,
                recaudado_saldo = detalle.recaudado_saldo,
                poliza_pago_saldo = detalle.pago_saldo,
                recaudado_corte = detalle.recaudado_corte,
                poliza_operacion = detalle.id_solicitud_poliza > 0
                    ? detalle.id_solicitud_poliza.ToString()
                    : string.Empty,
                destino = detalle.cod_destino > 0 ? detalle.cod_destino.ToString() : string.Empty,
                garantia = detalle.garantia_codigo,
                documento = detalle.documento,
                plazo = detalle.plazo,
                monto = detalle.monto_base,
                observaciones = detalle.observacion,
                // VB6 sbCargaPoliza: txtEstado = fxEstadoCuota(reg_creditos.estado); integrada no lo muestra.
                estado = MapearEstadoCuota(detalle.reg_estado),
                fecha = detalle.fechaforp.HasValue
                    ? detalle.fechaforp.Value.ToString("dd/MM/yyyy")
                    : string.Empty,
                plazo_transcurrido = detalle.plazo_transcurrido,
                proyectado = complemento.proyectado,
                pagado = detalle.pagado,
                pendiente = complemento.pendiente,
                anio = CrPolizasRegistro_PriDeduc_Anio_Obtener(complemento.pri_deduc),
                mes = CrPolizasRegistro_PriDeduc_Mes_Obtener(complemento.pri_deduc),
                destinos = complemento.destinos,
                garantias = complemento.garantias
            };
        }

        /// <summary>
        /// Obtiene las operaciones de retencion asociadas a la operacion principal.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="operacion"></param>
        /// <returns></returns>
        public ErrorDto<List<DropDownListaGenericaModel>> CrPolizasRegistro_OperacionPoliza_Obtener(
            int codEmpresa,
            int operacion)
        {
            if (operacion <= 0)
            {
                return CrPolizasRegistro_OperacionRequerida(new List<DropDownListaGenericaModel>());
            }

            const string sql = @"
            select distinct
                convert(varchar(20), isnull(Pol.id_solicitud_poliza, 0)) as item,
                convert(varchar(20), isnull(Pol.id_solicitud_poliza, 0)) as descripcion
            from CRD_OPERACION_POLIZAS Pol
            inner join CRD_CATALOGO_POLIZAS Cat
                on Pol.cod_poliza = Cat.cod_poliza
            where Pol.id_solicitud = @Operacion
              and isnull(Cat.integra_plan_pagos, 0) = 0
              and isnull(Pol.id_solicitud_poliza, 0) > 0
            order by descripcion;";

            return DbHelper.ExecuteListQuery<DropDownListaGenericaModel>(
                _portalDb,
                codEmpresa,
                sql,
                new { Operacion = operacion });
        }

        /// <summary>
        /// Obtiene los pagos de una poliza.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="operacion"></param>
        /// <param name="num_poliza"></param>
        /// <returns></returns>
        public ErrorDto<List<CrPolizasRegistroPagoItem>> CrPolizasRegistro_Pagos_Obtener(
            int codEmpresa, int operacion, int num_poliza)
        {
            if (operacion <= 0 || num_poliza <= 0)
            {
                return CrPolizasRegistro_OperacionPolizaRequerida(new List<CrPolizasRegistroPagoItem>());
            }

            const string sql = @"
                select
                    PAGO_FECHA as fecha,
                    PAGO_MONTO as monto,
                    PAGO_SALDO as saldo,
                    isnull(convert(varchar(200), PAGO_ULTIMO), '') as observacion
                from CRD_OPERACION_POLIZAS
                where id_solicitud = @Operacion
                  and num_poliza = @NumPoliza;";

            return DbHelper.ExecuteListQuery<CrPolizasRegistroPagoItem>(
                _portalDb,
                codEmpresa,
                sql,
                new
                {
                    Operacion = operacion,
                    NumPoliza = num_poliza
                });
        }

        /// <summary>
        /// Obtiene la recaudacion de una poliza.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="operacion"></param>
        /// <param name="num_poliza"></param>
        /// <returns></returns>
        public ErrorDto<List<CrPolizasRegistroRecaudacionItem>> CrPolizasRegistro_Recaudacion_Obtener(
            int codEmpresa, int operacion, int num_poliza)
        {
            if (operacion <= 0 || num_poliza <= 0)
            {
                return CrPolizasRegistro_OperacionPolizaRequerida(new List<CrPolizasRegistroRecaudacionItem>());
            }

            const string sql = @"
                select
                    RECAUDADO_CORTE as fecha,
                    RECAUDADO_MONTO as monto,
                    RECAUDADO_SALDO as saldo,
                    '' as usuario
                from CRD_OPERACION_POLIZAS
                where id_solicitud = @Operacion
                  and num_poliza = @NumPoliza;";

            return DbHelper.ExecuteListQuery<CrPolizasRegistroRecaudacionItem>(
                _portalDb,
                codEmpresa,
                sql,
                new
                {
                    Operacion = operacion,
                    NumPoliza = num_poliza
                });
        }

        /// <summary>
        /// Obtiene los acreedores asociados a la poliza.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="operacion"></param>
        /// <param name="num_poliza"></param>
        /// <returns></returns>
        public ErrorDto<List<CrPolizasRegistroAcreedorItem>> CrPolizasRegistro_Acreedores_Obtener(
            int codEmpresa, int operacion, int num_poliza)
        {
            if (operacion <= 0 || num_poliza <= 0)
            {
                return CrPolizasRegistro_OperacionPolizaRequerida(new List<CrPolizasRegistroAcreedorItem>());
            }

            const string sql = @"
                select
                    rtrim(Acr.cod_acreedor) as cod_acreedor,
                    rtrim(isnull(Acr.identificacion, '')) as identificacion,
                    rtrim(isnull(Acr.nombre, '')) as nombre,
                    Apl.registro_fecha,
                    rtrim(isnull(Apl.registro_usuario, '')) as registro_usuario,
                    cast(case when Apl.registro_fecha is null then 0 else 1 end as bit) as checked_item
                from CRD_POLIZAS_ACREEDORES Acr
                inner join CRD_POLIZAS_ACREEDOR_ASG Asg
                    on Acr.cod_acreedor = Asg.cod_acreedor
                left join CRD_OPERACION_POLIZAS_ACREEDORES Apl
                    on Acr.cod_acreedor = Apl.cod_acreedor
                   and Apl.id_solicitud = @Operacion
                   and Apl.num_poliza = @NumPoliza
                where Acr.activo = 1
                  and Asg.cod_poliza =
                    (
                        select top 1 cod_poliza
                        from CRD_OPERACION_POLIZAS
                        where id_solicitud = @Operacion
                          and num_poliza = @NumPoliza
                    )
                order by Apl.registro_fecha desc, Acr.cod_acreedor;";

            return DbHelper.ExecuteListQuery<CrPolizasRegistroAcreedorItem>(
                _portalDb,
                codEmpresa,
                sql,
                new
                {
                    Operacion = operacion,
                    NumPoliza = num_poliza
                });
        }

        /// <summary>
        /// Obtiene destinos y garantias para el alta de una poliza a partir de la linea seleccionada.
        /// Usa el CODIGO_RETENCION de la linea, igual que el formulario VB6 (sbSTCargaCboDestinos / sbSTCargaCboGarantia).
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="codPoliza"></param>
        /// <returns></returns>
        public ErrorDto<CrPolizasRegistroCatalogosData> CrPolizasRegistro_Catalogos_Obtener(
            int codEmpresa,
            string codPoliza)
        {
            if (string.IsNullOrWhiteSpace(codPoliza))
            {
                return DbHelper.CreateErrorResponse(
                    "Debe indicar la l&iacute;nea de p&oacute;liza.",
                    -2,
                    new CrPolizasRegistroCatalogosData());
            }

            var resultado = new CrPolizasRegistroCatalogosData
            {
                primer_deduccion = Convert.ToInt32(_seguimientoDb.fxPrimerDeduccion(codEmpresa)),
                fecha_servidor = CrPolizasRegistro_FechaServidor_Obtener(codEmpresa)
            };

            var retencionResp = CrPolizasRegistro_PolizaRetencionData_Obtener(codEmpresa, codPoliza);
            if (retencionResp.Code != 0)
            {
                return DbHelper.CreateErrorResponse(
                    retencionResp.Description ?? "No fue posible obtener la l&iacute;nea de p&oacute;liza.",
                    retencionResp.Code.GetValueOrDefault(-1),
                    resultado);
            }

            string codigo = retencionResp.Result?.codigo_retencion ?? string.Empty;
            if (string.IsNullOrWhiteSpace(codigo))
            {
                return DbHelper.CreateOkResponse(resultado);
            }

            var destinosResp = CrPolizasRegistro_Destinos_Obtener(codEmpresa, codigo);
            if (destinosResp.Code != 0)
            {
                return DbHelper.CreateErrorResponse(
                    destinosResp.Description ?? "No fue posible cargar los destinos de la p&oacute;liza.",
                    destinosResp.Code.GetValueOrDefault(-1),
                    resultado);
            }

            var garantiasResp = CrPolizasRegistro_Garantias_Obtener(codEmpresa, codigo);
            if (garantiasResp.Code != 0)
            {
                return DbHelper.CreateErrorResponse(
                    garantiasResp.Description ?? "No fue posible cargar las garant&iacute;as de la p&oacute;liza.",
                    garantiasResp.Code.GetValueOrDefault(-1),
                    resultado);
            }

            resultado.destinos = destinosResp.Result ?? new();
            resultado.garantias = garantiasResp.Result ?? new();
            return DbHelper.CreateOkResponse(resultado);
        }

        /// <summary>
        /// Obtiene los destinos permitidos para la linea.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="codigo"></param>
        /// <returns></returns>
        private ErrorDto<List<DropDownListaGenericaModel>> CrPolizasRegistro_Destinos_Obtener(
            int codEmpresa,
            string codigo)
        {
            const string sql = @"
                select
                    convert(varchar(20), D.cod_destino) as item,
                    rtrim(D.descripcion) as descripcion
                from catalogo_destinos D
                inner join catalogo_destinosASG C
                    on D.cod_destino = C.cod_destino
                where C.codigo = @Codigo
                order by D.prioridad asc;";

            return DbHelper.ExecuteListQuery<DropDownListaGenericaModel>(
                _portalDb,
                codEmpresa,
                sql,
                new { Codigo = (codigo ?? string.Empty).Trim() });
        }

        /// <summary>
        /// Obtiene las garantias permitidas para la linea.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="codigo"></param>
        /// <returns></returns>
        private ErrorDto<List<DropDownListaGenericaModel>> CrPolizasRegistro_Garantias_Obtener(
            int codEmpresa,
            string codigo)
        {
            const string sql = @"
                select
                    rtrim(G.garantia) as item,
                    rtrim(G.descripcion) as descripcion
                from crd_catalogo_garantias C
                inner join crd_garantia_tipos G
                    on C.garantia = G.garantia
                where C.codigo = @Codigo
                order by G.descripcion;";

            return DbHelper.ExecuteListQuery<DropDownListaGenericaModel>(
                _portalDb,
                codEmpresa,
                sql,
                new { Codigo = (codigo ?? string.Empty).Trim() });
        }

        /// <summary>
        /// Obtiene las cuotas disponibles del plan de pagos.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="operacion"></param>
        /// <returns></returns>
        public ErrorDto<List<DropDownListaGenericaModel>> CrPolizasRegistro_PlanPagos_Obtener(
            int codEmpresa,
            int operacion,
            string usuario)
        {
            if (operacion <= 0)
            {
                return CrPolizasRegistro_OperacionRequerida(new List<DropDownListaGenericaModel>());
            }

            // VB6 sbCargaOperacion: el combo de plan solo se llena si SysPlanPagos = 1.
            if (!CrPolizasRegistro_SysPlanPagos(codEmpresa, usuario))
            {
                return DbHelper.CreateOkResponse(new List<DropDownListaGenericaModel>());
            }

            const string sql = @"
                select
                    convert(varchar(20), id_seq) as item,
                    'No.Cuota: ' + convert(varchar(20), num_cuota)
                    + '   Fecha Pago: ' + isnull(convert(varchar(10), Fecha_Pago, 103), '')
                    + ' (' + isnull(convert(varchar(10), Fecha_Inicio, 103), '')
                    + ' : ' + isnull(convert(varchar(10), Fecha_corte, 103), '') + ')' as descripcion
                from crd_operacion_plan_pagos
                where id_solicitud = @Operacion
                  and estado not in ('C')
                  and num_cuota > 0
                  and num_cuota_madre = 0
                order by id_seq;";

            return DbHelper.ExecuteListQuery<DropDownListaGenericaModel>(
                _portalDb,
                codEmpresa,
                sql,
                new { Operacion = operacion });
        }

        /// <summary>
        /// Obtiene los beneficiarios asociados a la poliza.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="operacion"></param>
        /// <param name="numPoliza"></param>
        /// <returns></returns>
        public ErrorDto<List<CrPolizasRegistroBeneficiarioItem>> CrPolizasRegistro_Beneficiarios_Obtener(
            int codEmpresa,
            int operacion,
            int numPoliza)
        {
            if (operacion <= 0 || numPoliza <= 0)
            {
                return CrPolizasRegistro_OperacionPolizaRequerida(new List<CrPolizasRegistroBeneficiarioItem>());
            }

            const string sql = @"
                select
                    rtrim(convert(varchar(20), isnull(id_beneficiario, 0))) as id_beneficiario,
                    rtrim(isnull(nombre, '')) as nombre,
                    FechaNac as fecha_nac,
                    rtrim(convert(varchar(20), isnull(parentesco, ''))) as parentesco,
                    isnull(porcentaje, 0) as porcentaje
                from CRD_OPERACION_POLIZAS_BENEFICIARIOS
                where id_solicitud = @Operacion
                  and num_poliza = @NumPoliza
                order by id_beneficiario;";

            var resp = DbHelper.ExecuteListQuery<CrPolizasRegistroBeneficiarioItem>(
                _portalDb,
                codEmpresa,
                sql,
                new
                {
                    Operacion = operacion,
                    NumPoliza = numPoliza
                });

            if (resp.Code != 0)
            {
                return DbHelper.CreateErrorResponse(
                    resp.Description ?? "No fue posible obtener los beneficiarios.",
                    resp.Code.GetValueOrDefault(-1),
                    new List<CrPolizasRegistroBeneficiarioItem>());
            }

            foreach (var item in resp.Result ?? new List<CrPolizasRegistroBeneficiarioItem>())
            {
                item.parentesco = MAfilicacionDB.fxParentesco_Obtener(item.parentesco);
            }

            return DbHelper.CreateOkResponse(resp.Result ?? new List<CrPolizasRegistroBeneficiarioItem>());
        }
    }
}