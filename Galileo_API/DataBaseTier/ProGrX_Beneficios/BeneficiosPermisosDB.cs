using Dapper;
using Galileo.Models;
using Galileo.Models.AF;
using Galileo.Models.ERROR;

namespace Galileo.DataBaseTier.ProGrX_Beneficios
{
    /// <summary>
    /// Acceso a datos de los permisos de usuario por categoría de beneficios (AFI_BENE_GRUPOS_ROLES).
    /// </summary>
    public class BeneficiosPermisosDB
    {
        private readonly IConfiguration _config;

        public BeneficiosPermisosDB(IConfiguration config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
        }

        /// <summary>
        /// Obtiene las filas de permisos del usuario (todas las categorías).
        /// </summary>
        public ErrorDto<List<BenePermisoFila>> PermisosUsuario_Obtener(int codEmpresa, string usuario)
        {
            const string sql = @"
                SELECT COD_CATEGORIA, I_CAMBIAR_ESTADO, I_MODIFICA_EXPEDIENTE, I_TRASLADO_TESORERIA,
                       I_PAGO_PROGRAMAR, I_PAGO_APROBAR_M, I_PAGO_REALIZAR, I_INGRESAR_SOLICITUD, I_PERIODO,
                       I_PAGO_CONSULTA, I_APROBAR, I_RECHAZAR, I_ANULAR, I_DEVOLVER_RESOLUCION
                FROM AFI_BENE_GRUPOS_ROLES
                WHERE USUARIO = @usuario";

            return DbHelper.WithConn(new PortalDB(_config), codEmpresa, connection =>
                connection.Query<BenePermisoFila>(sql, new { usuario }).ToList());
        }

        /// <summary>
        /// Obtiene la categoría de un beneficio; vacío si el beneficio no existe.
        /// </summary>
        public ErrorDto<string?> CategoriaBeneficio_Obtener(int codEmpresa, string codBeneficio)
        {
            const string sql = "SELECT COD_CATEGORIA FROM AFI_BENEFICIOS WHERE COD_BENEFICIO = @codBeneficio";

            return DbHelper.WithConn<string?>(new PortalDB(_config), codEmpresa, connection =>
                connection.QueryFirstOrDefault<string>(sql, new { codBeneficio }));
        }
    }
}
