using Microsoft.Data.SqlClient;
using Dapper;
using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo.Models.ProGrX.Clientes;
using System.Data;

namespace Galileo.DataBaseTier
{
    public partial class FrmAFPrincipalDB
    {
        /// <summary>
        /// Carga los catálogos de Unidad Programática y Unidad de Trabajo
        /// utilizados por la versión ASE de afiliación.
        /// </summary>
        /// <param name="connection">Conexión abierta a la base de datos de la empresa.</param>
        /// <param name="catalogos">Contenedor de catálogos que se devolverá a la pantalla.</param>
        private static void CargarCatalogosUnidadesAse(
            IDbConnection connection,
            AfCatalogosGeneralesDto catalogos)
        {
            catalogos.UProgramaticas = connection.Query<DropDownListaGenericaModel>(
                @"IF OBJECT_ID('dbo.UProgramatica', 'U') IS NOT NULL
                  SELECT RTRIM(Codigo) AS item, RTRIM(Descripcion) AS descripcion
                  FROM dbo.UProgramatica
                  ORDER BY Descripcion;").ToList();

            catalogos.UTrabajos = connection.Query<DropDownListaGenericaModel>(
                @"IF OBJECT_ID('dbo.UTrabajo', 'U') IS NOT NULL
                  SELECT RTRIM(UT_Codigo) AS item, RTRIM(UT_Descripcion) AS descripcion
                  FROM dbo.UTrabajo
                  ORDER BY UT_Descripcion;").ToList();
        }

        private const int TIPO_ID_DIMEX = 4;

        /// <summary>
        /// Largos por tipo de identificación. Con el parámetro AFI_PARAMETROS '20' en 'S', la
        /// identificación DIMEX es de 11 dígitos y el campo DIMEX usa AFI_TIPOS_IDS.LARGO_MINIMO.
        /// </summary>
        private const string SqlTiposIdLargos = @"
            SELECT T.TIPO_ID AS TipoId,
                   CASE WHEN P.ACTIVO = 1 AND T.TIPO_ID = 4 THEN 11
                        ELSE ISNULL(T.LARGO_MINIMO, 0) END AS Largo,
                   CASE WHEN P.ACTIVO = 1 AND T.TIPO_ID = 4 THEN T.LARGO_MINIMO END AS LargoDimex
            FROM dbo.AFI_TIPOS_IDS T
            CROSS JOIN (SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.AFI_PARAMETROS
                                                 WHERE COD_PARAMETRO = '20' AND VALOR = 'S')
                                    THEN 1 ELSE 0 END AS ACTIVO) P
            WHERE @TipoId IS NULL OR T.TIPO_ID = @TipoId
            ORDER BY T.TIPO_ID;";

        private static AfTipoIdLargoDto? AF_TipoId_Largo_Consultar(SqlConnection connection, int tipoId) =>
            connection.QueryFirstOrDefault<AfTipoIdLargoDto>(SqlTiposIdLargos, new { TipoId = tipoId });

        /// <summary>
        /// Indica si la persona está en la nómina de la institución (AFI_PADRON), como fxValida de VB6.
        /// </summary>
        public ErrorDto<bool> AF_PersonaNomina_Existe(int CodEmpresa, string cedula, int institucion)
        {
            var result = DbHelper.WithConn(CreatePortalDb(), CodEmpresa, connection =>
                connection.ExecuteScalar<int>(
                    @"SELECT COUNT(*) FROM dbo.AFI_PADRON
                      WHERE CEDULA = @Cedula AND INSTITUCION = @Institucion",
                    new { Cedula = (cedula ?? string.Empty).Trim(), Institucion = institucion }));

            return result.Code == 0
                ? DbHelper.CreateOkResponse(result.Result > 0)
                : DbHelper.CreateErrorResponse(
                    result.Description ?? "No se pudo consultar la nómina de la institución.",
                    -1,
                    false);
        }

        /// <summary>
        /// Obtiene el largo exacto de la identificación por tipo (AFI_TIPOS_IDS.LARGO_MINIMO).
        /// </summary>
        /// <param name="CodEmpresa">Código de empresa.</param>
        /// <returns>Tipos de identificación con su largo; 0 cuando la tabla no define largo.</returns>
        public ErrorDto<List<AfTipoIdLargoDto>> AF_TiposId_Largos_Obtener(int CodEmpresa)
        {
            return DbHelper.ExecuteListQuery<AfTipoIdLargoDto>(
                CreatePortalDb(),
                CodEmpresa,
                SqlTiposIdLargos,
                new { TipoId = (int?)null });
        }
    }
}
