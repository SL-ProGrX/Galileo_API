using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX_Contabilidad;
using System.Collections.Generic;

namespace Galileo_API.DataBaseTier.ProGrX_Contabilidad
{
    public class FrmCntXDiferidosGeneracionDB
    {
        private const string MsgPeriodoCerrado = "El período actual se encuentra cerrado o no se ha creado, verifique...";
        private const string MsgYaGenerado = "El diferido ya tiene un asiento generado en este período.";

        private const string SqlGeneradosPeriodo = @"
            select cod_diferido, cod_difPlantilla
              from CntX_Diferido_Historico
             where cod_contabilidad = @Contabilidad and anio = @Anio and mes = @Mes";

        private readonly PortalDB _portalDb;
        private readonly MCntXCalculosDb _mCalculos;

        public FrmCntXDiferidosGeneracionDB(IConfiguration config)
        {
            _portalDb = new PortalDB(config);
            _mCalculos = new MCntXCalculosDb(config);
        }

        /// <summary>
        /// Consulta los diferidos pendientes por generar usando el SP spCntX_Diferido_Pendientes.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa.</param>
        /// <param name="param">Parámetros de consulta.</param>
        /// <returns>Lista de diferidos pendientes.</returns>
        public ErrorDto<List<CntXDiferidoPendienteDto>> Diferidos_Pendientes_Lista(int codEmpresa, CntXDiferidoPendienteParams param)
        {
            var sql = "spCntX_Diferido_Pendientes";
            var parameters = new
            {
                Contabilidad = param.CodContabilidad,
                Anio = param.PeriodoAnio,
                Mes = param.PeriodoMes
            };

            var pendientes = DbHelper.ExecuteListQuery<CntXDiferidoPendienteDto>(
                _portalDb,
                codEmpresa,
                sql,
                parameters
            );
            if (pendientes.Code == -1 || pendientes.Result == null)
                return pendientes;

            var generados = Generados_Periodo(codEmpresa, param.CodContabilidad, param.PeriodoAnio, param.PeriodoMes);
            if (generados.Code == -1)
                return DbHelper.CreateErrorResponse<List<CntXDiferidoPendienteDto>>(generados.Description ?? string.Empty);

            var yaGenerados = (generados.Result ?? [])
                .Select(g => (g.Cod_Diferido, g.Cod_DifPlantilla))
                .ToHashSet();
            pendientes.Result = pendientes.Result
                .Where(p => !yaGenerados.Contains((p.Cod_Diferido, p.Cod_DifPlantilla)))
                .ToList();
            return pendientes;
        }

        private ErrorDto<List<CntXDiferidoPendienteDto>> Generados_Periodo(int codEmpresa, int codContabilidad, int anio, int mes)
        {
            return DbHelper.ExecuteListQuery<CntXDiferidoPendienteDto>(
                _portalDb,
                codEmpresa,
                SqlGeneradosPeriodo,
                new { Contabilidad = codContabilidad, Anio = anio, Mes = mes }
            );
        }

        /// <summary>
        /// Ejecuta el SP spCntX_Diferido_Asiento para registrar el asiento de un diferido.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa.</param>
        /// <param name="param">Parámetros del asiento.</param>
        /// <returns>Resultado con TipoDoc y NumDoc.</returns>
        public ErrorDto<CntXDiferidoAsientoResult?> Diferido_Asiento(int codEmpresa, CntXDiferidoAsientoParams param)
        {
            if (!_mCalculos.FxCntX_PeriodoVerifica(codEmpresa, param.CodContabilidad, param.Anio, param.Mes))
            {
                return new ErrorDto<CntXDiferidoAsientoResult?>
                {
                    Code = -1,
                    Description = MsgPeriodoCerrado
                };
            }

            var generados = Generados_Periodo(codEmpresa, param.CodContabilidad, param.Anio, param.Mes);
            if (generados.Code == -1)
                return DbHelper.CreateErrorResponse<CntXDiferidoAsientoResult?>(generados.Description ?? string.Empty);

            // En el SP, "Plantilla" es cod_diferido y "Diferido" es cod_difPlantilla
            if (generados.Result?.Exists(g => g.Cod_Diferido == param.Plantilla && g.Cod_DifPlantilla == param.Diferido) == true)
                return DbHelper.CreateErrorResponse<CntXDiferidoAsientoResult?>(MsgYaGenerado);

            var sql = "spCntX_Diferido_Asiento";
            var parameters = new
            {
                Contabilidad = param.CodContabilidad,
                param.Plantilla,
                param.Diferido,
                param.Anio,
                param.Mes,
                param.Usuario
            };

            return DbHelper.ExecuteSingleQuery<CntXDiferidoAsientoResult>(
                _portalDb,codEmpresa, sql, default, parameters
            );
        }

    }
}
