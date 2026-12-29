using System.Data;
using Dapper;
using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo.Models.ProGrX.Clientes;

namespace Galileo.DataBaseTier.ProGrX.Clientes
{
    public class FrmAfLiquidacionReportesDB
    {
        private readonly IConfiguration _config;
        
        private const string SqlInstituciones = @"
                    SELECT cod_institucion AS item,
                           descripcion
                    FROM dbo.instituciones;";

        private const string SqlLiquidacion = @"
                    SELECT L.mortalidad,
                           L.tneto,
                           B.descripcion
                    FROM dbo.liquidacion L
                    LEFT JOIN dbo.Tes_Bancos B
                        ON L.cod_banco = B.id_banco
                    WHERE L.consec = @Liquidacion;";

        private const string SqlCausas = @"
                    SELECT CAST(id_causa AS varchar(10)) AS item,
                           RTRIM(descripcion) AS descripcion
                    FROM dbo.causas_renuncias
                    ORDER BY id_causa;";

        private const string SpVersusRenunciaCreditos = "spAFI_Liquidacion_versus_Renuncia_Creditos";
        private const string SpVersusRenunciaFondos = "spAFI_Liquidacion_versus_Renuncia_Fondos";

        public FrmAfLiquidacionReportesDB(IConfiguration config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
        }

        /// <summary>
        /// Obtiene la lista de instituciones disponibles para reportes de liquidación.
        /// </summary>
        /// <param name="CodEmpresa">Código de empresa.</param>
        /// <returns>Listado de instituciones.</returns>
        public ErrorDto<List<DropDownListaGenericaModel>> AF_LiqReportes_Instituciones_Obtener(int CodEmpresa)
        {
            return DbHelper.ExecuteListQuery<DropDownListaGenericaModel>(
                CreatePortalDb(),
                CodEmpresa,
                SqlInstituciones);
        }


        /// <summary>
        /// Obtiene los datos de una liquidación para reportes.
        /// </summary>
        /// <param name="CodEmpresa">Código de empresa.</param>
        /// <param name="liquidacion">Consecutivo de liquidación.</param>
        /// <returns>Datos de la liquidación.</returns>
        public ErrorDto<AfLiquidacionReportesData?> AF_LiqReportes_Obtener(int CodEmpresa, int liquidacion)
        {
            return DbHelper.ExecuteSingleQuery<AfLiquidacionReportesData>(
                CreatePortalDb(),
                CodEmpresa,
                SqlLiquidacion,
                null,
                new
                {
                    Liquidacion = liquidacion
                });
        }


        /// <summary>
        /// Obtiene las causas de renuncia para el filtro de los reportes.
        /// </summary>
        /// <param name="CodEmpresa">Código de empresa.</param>
        /// <returns>Listado de causas.</returns>
        public ErrorDto<List<DropDownListaGenericaModel>> AF_LiqReportes_Causas_Obtener(int CodEmpresa)
        {
            return DbHelper.ExecuteListQuery<DropDownListaGenericaModel>(
                CreatePortalDb(),
                CodEmpresa,
                SqlCausas);
        }

        /// <summary>
        /// Obtiene el comparativo de renuncia contra liquidación de créditos.
        /// </summary>
        /// <param name="CodEmpresa">Código de empresa.</param>
        /// <param name="filtros">Filtros de la pantalla (0 / '00' = todos).</param>
        /// <returns>Operaciones comparadas.</returns>
        public ErrorDto<List<AfLiqVersusRenunciaCreditoData>> AF_LiqReportes_VersusRenunciaCreditos_Obtener(
            int CodEmpresa, AfLiqVersusRenunciaFiltros filtros)
        {
            return ConsultarVersusRenuncia<AfLiqVersusRenunciaCreditoData>(
                CodEmpresa, SpVersusRenunciaCreditos, filtros);
        }


        /// <summary>
        /// Obtiene el comparativo de renuncia contra liquidación de fondos.
        /// </summary>
        /// <param name="CodEmpresa">Código de empresa.</param>
        /// <param name="filtros">Filtros de la pantalla (0 / '00' = todos).</param>
        /// <returns>Contratos comparados.</returns>
        public ErrorDto<List<AfLiqVersusRenunciaFondoData>> AF_LiqReportes_VersusRenunciaFondos_Obtener(
            int CodEmpresa, AfLiqVersusRenunciaFiltros filtros)
        {
            return ConsultarVersusRenuncia<AfLiqVersusRenunciaFondoData>(
                CodEmpresa, SpVersusRenunciaFondos, filtros);
        }

        /// <summary>
        /// Ejecuta un SP comparativo de renuncia contra liquidación.
        /// </summary>
        private ErrorDto<List<T>> ConsultarVersusRenuncia<T>(
            int codEmpresa, string procedimiento, AfLiqVersusRenunciaFiltros filtros)
        {
            var result = DbHelper.WithConn(
                CreatePortalDb(),
                codEmpresa,
                conn => conn.Query<T>(
                    procedimiento,
                    new
                    {
                        filtros.FechaInicio,
                        filtros.FechaCorte,
                        filtros.IdCausa,
                        filtros.Institucion,
                        filtros.Filtro,
                        filtros.Desembolso,
                        filtros.ExcluirRevesadas,
                        UP = filtros.UnidadProgramatica
                    },
                    commandType: CommandType.StoredProcedure).ToList());
            result.Result ??= new List<T>();
            return result!;
        }

        /// <summary>
        /// Crea una instancia de acceso al portal usando la configuración inyectada.
        /// </summary>
        private PortalDB CreatePortalDb() => new(_config);
    }
}