using Dapper;
using Galileo.Models.AF;
using Galileo.Models.ERROR;
using Microsoft.Data.SqlClient;

namespace Galileo.DataBaseTier.ProGrX_Beneficios
{
    public partial class FrmAfBeneficioRolesDB
    {
        private const string ColumnasPermisos =
            "I_CAMBIAR_ESTADO, I_MODIFICA_EXPEDIENTE, I_TRASLADO_TESORERIA, I_PAGO_PROGRAMAR, I_PAGO_APROBAR_M, " +
            "I_PAGO_REALIZAR, I_INGRESAR_SOLICITUD, I_PERIODO, I_PAGO_CONSULTA, I_APROBAR, I_RECHAZAR, I_ANULAR, I_DEVOLVER_RESOLUCION";

        private const string SqlCopiarActualizar = @"
            UPDATE r SET
                r.I_CAMBIAR_ESTADO = p.I_CAMBIAR_ESTADO, r.I_MODIFICA_EXPEDIENTE = p.I_MODIFICA_EXPEDIENTE,
                r.I_TRASLADO_TESORERIA = p.I_TRASLADO_TESORERIA, r.I_PAGO_PROGRAMAR = p.I_PAGO_PROGRAMAR,
                r.I_PAGO_APROBAR_M = p.I_PAGO_APROBAR_M, r.I_PAGO_REALIZAR = p.I_PAGO_REALIZAR,
                r.I_INGRESAR_SOLICITUD = p.I_INGRESAR_SOLICITUD,
                r.I_PAGO_CONSULTA = p.I_PAGO_CONSULTA, r.I_APROBAR = p.I_APROBAR, r.I_RECHAZAR = p.I_RECHAZAR,
                r.I_ANULAR = p.I_ANULAR, r.I_DEVOLVER_RESOLUCION = p.I_DEVOLVER_RESOLUCION,
                r.MODIFICA_USUARIO = @registraUser, r.MODIFICA_FECHA = GETDATE()
            FROM AFI_BENE_GRUPOS_ROLES r
            INNER JOIN AFI_BENE_USERG u ON u.USUARIO = r.USUARIO AND u.COD_GRUPO = @codGrupo
            INNER JOIN AFI_BENE_GRUPO_PERMISOS p ON p.COD_GRUPO = u.COD_GRUPO AND p.COD_CATEGORIA = r.COD_CATEGORIA
            WHERE (@usuario IS NULL OR u.USUARIO = @usuario)";

        private const string SqlCopiarInsertar = @"
            INSERT INTO AFI_BENE_GRUPOS_ROLES (COD_CATEGORIA, USUARIO, " + ColumnasPermisos + @", REGISTRO_USUARIO, REGISTRO_FECHA)
            SELECT p.COD_CATEGORIA, u.USUARIO, p.I_CAMBIAR_ESTADO, p.I_MODIFICA_EXPEDIENTE, p.I_TRASLADO_TESORERIA,
                   p.I_PAGO_PROGRAMAR, p.I_PAGO_APROBAR_M, p.I_PAGO_REALIZAR, p.I_INGRESAR_SOLICITUD, p.I_PERIODO,
                   p.I_PAGO_CONSULTA, p.I_APROBAR, p.I_RECHAZAR, p.I_ANULAR, p.I_DEVOLVER_RESOLUCION,
                   @registraUser, GETDATE()
            FROM AFI_BENE_USERG u
            INNER JOIN AFI_BENE_GRUPO_PERMISOS p ON p.COD_GRUPO = u.COD_GRUPO
            WHERE u.COD_GRUPO = @codGrupo
              AND (@usuario IS NULL OR u.USUARIO = @usuario)
              AND NOT EXISTS (SELECT 1 FROM AFI_BENE_GRUPOS_ROLES r
                              WHERE r.COD_CATEGORIA = p.COD_CATEGORIA AND r.USUARIO = u.USUARIO)";

        /// <summary>
        /// Obtiene los permisos del rol en todas las categorías; las no configuradas se devuelven en falso.
        /// </summary>
        public ErrorDto<List<BeneGrupoPermisoDto>> GrupoPermisos_Obtener(int CodCliente, string cod_grupo)
        {
            const string sql = @"
                SELECT c.COD_CATEGORIA AS cod_categoria, c.DESCRIPCION AS descripcion, @codGrupo AS cod_grupo,
                       CASE WHEN p.COD_GRUPO IS NULL THEN 0 ELSE 1 END AS configurado,
                       ISNULL(p.I_CAMBIAR_ESTADO, 0) AS i_cambiar_estado, ISNULL(p.I_MODIFICA_EXPEDIENTE, 0) AS i_modifica_expediente,
                       ISNULL(p.I_TRASLADO_TESORERIA, 0) AS i_traslado_tesoreria, ISNULL(p.I_PAGO_PROGRAMAR, 0) AS i_pago_programar,
                       ISNULL(p.I_PAGO_APROBAR_M, 0) AS i_pago_aprobar_m, ISNULL(p.I_PAGO_REALIZAR, 0) AS i_pago_realizar,
                       ISNULL(p.I_INGRESAR_SOLICITUD, 0) AS i_ingresar_solicitud, ISNULL(p.I_PERIODO, 0) AS i_periodo,
                       ISNULL(p.I_PAGO_CONSULTA, 0) AS i_pago_consulta, ISNULL(p.I_APROBAR, 0) AS i_aprobar,
                       ISNULL(p.I_RECHAZAR, 0) AS i_rechazar, ISNULL(p.I_ANULAR, 0) AS i_anular,
                       ISNULL(p.I_DEVOLVER_RESOLUCION, 0) AS i_devolver_resolucion
                FROM AFI_BENE_CATEGORIAS c
                LEFT JOIN AFI_BENE_GRUPO_PERMISOS p ON p.COD_CATEGORIA = c.COD_CATEGORIA AND p.COD_GRUPO = @codGrupo
                ORDER BY c.COD_CATEGORIA";

            return DbHelper.ExecuteListQuery<BeneGrupoPermisoDto>(CreatePortalDb(), CodCliente, sql,
                new { codGrupo = cod_grupo.Trim() });
        }

        /// <summary>
        /// Guarda (inserta o actualiza) los permisos del rol en una categoría.
        /// </summary>
        public ErrorDto GrupoPermiso_Guardar(int CodCliente, BeneGrupoPermisoDto permiso, string registraUser)
        {
            const string sqlExiste = @"
                SELECT CASE WHEN EXISTS (SELECT 1 FROM AFI_BENEFICIO_GRUPOS WHERE COD_GRUPO = @codGrupo)
                             AND EXISTS (SELECT 1 FROM AFI_BENE_CATEGORIAS WHERE COD_CATEGORIA = @codCategoria)
                            THEN 1 ELSE 0 END";

            const string sqlGuardar = @"
                IF EXISTS (SELECT 1 FROM AFI_BENE_GRUPO_PERMISOS WHERE COD_GRUPO = @codGrupo AND COD_CATEGORIA = @codCategoria)
                    UPDATE AFI_BENE_GRUPO_PERMISOS SET
                        I_CAMBIAR_ESTADO = @cambiarEstado, I_MODIFICA_EXPEDIENTE = @modificaExpediente,
                        I_TRASLADO_TESORERIA = @trasladoTesoreria, I_PAGO_PROGRAMAR = @pagoProgramar,
                        I_PAGO_APROBAR_M = @pagoAprobarM, I_PAGO_REALIZAR = @pagoRealizar,
                        I_INGRESAR_SOLICITUD = @ingresarSolicitud, I_PERIODO = @periodo,
                        I_PAGO_CONSULTA = @pagoConsulta, I_APROBAR = @aprobar, I_RECHAZAR = @rechazar,
                        I_ANULAR = @anular, I_DEVOLVER_RESOLUCION = @devolverResolucion,
                        MODIFICA_USUARIO = @registraUser, MODIFICA_FECHA = GETDATE()
                    WHERE COD_GRUPO = @codGrupo AND COD_CATEGORIA = @codCategoria
                ELSE
                    INSERT INTO AFI_BENE_GRUPO_PERMISOS (COD_GRUPO, COD_CATEGORIA, " + ColumnasPermisos + @", REGISTRO_USUARIO, REGISTRO_FECHA)
                    VALUES (@codGrupo, @codCategoria, @cambiarEstado, @modificaExpediente, @trasladoTesoreria, @pagoProgramar,
                            @pagoAprobarM, @pagoRealizar, @ingresarSolicitud, @periodo, @pagoConsulta, @aprobar, @rechazar,
                            @anular, @devolverResolucion, @registraUser, GETDATE())";

            var parametros = ParametrosPermiso(permiso, registraUser);

            var result = DbHelper.WithConn(CreatePortalDb(), CodCliente, connection =>
            {
                if (connection.QueryFirst<int>(sqlExiste, parametros) == 0)
                {
                    return false;
                }

                connection.Execute(sqlGuardar, parametros);
                return true;
            });

            if (result.Code == -1)
            {
                return DbHelper.ErrorResponse(result.Description ?? "No se pudo guardar el permiso del rol");
            }

            return result.Result
                ? DbHelper.OkResponse("Permiso del rol guardado")
                : DbHelper.ErrorResponse("El rol o la categoría no existen");
        }

        /// <summary>
        /// Arma los parámetros SQL del permiso del rol (los indicadores booleanos se guardan como 0/1).
        /// </summary>
        private static object ParametrosPermiso(BeneGrupoPermisoDto permiso, string registraUser)
        {
            return new
            {
                codGrupo = permiso.cod_grupo.Trim(),
                codCategoria = permiso.cod_categoria.Trim(),
                cambiarEstado = permiso.i_cambiar_estado ? 1 : 0,
                modificaExpediente = permiso.i_modifica_expediente ? 1 : 0,
                trasladoTesoreria = permiso.i_traslado_tesoreria ? 1 : 0,
                pagoProgramar = permiso.i_pago_programar ? 1 : 0,
                pagoAprobarM = permiso.i_pago_aprobar_m ? 1 : 0,
                pagoRealizar = permiso.i_pago_realizar ? 1 : 0,
                ingresarSolicitud = permiso.i_ingresar_solicitud ? 1 : 0,
                periodo = permiso.i_periodo ? 1 : 0,
                pagoConsulta = permiso.i_pago_consulta ? 1 : 0,
                aprobar = permiso.i_aprobar ? 1 : 0,
                rechazar = permiso.i_rechazar ? 1 : 0,
                anular = permiso.i_anular ? 1 : 0,
                devolverResolucion = permiso.i_devolver_resolucion ? 1 : 0,
                registraUser
            };
        }

        /// <summary>
        /// Copia los permisos del rol a sus miembros (a uno solo si se indica usuario) en AFI_BENE_GRUPOS_ROLES.
        /// Actualiza las filas existentes e inserta las que no existan, sin crear duplicados.
        /// </summary>
        public ErrorDto<int> GrupoPermisos_Copiar(int CodCliente, string cod_grupo, string? usuario, string registraUser)
        {
            var parametros = new
            {
                codGrupo = cod_grupo.Trim(),
                usuario = string.IsNullOrWhiteSpace(usuario) ? null : usuario.Trim(),
                registraUser
            };

            return DbHelper.WithConn(CreatePortalDb(), CodCliente, connection =>
            {
                connection.Open();
                using var transaccion = connection.BeginTransaction();
                var filas = connection.Execute(SqlCopiarActualizar, parametros, transaccion)
                          + connection.Execute(SqlCopiarInsertar, parametros, transaccion);
                transaccion.Commit();
                return filas;
            });
        }
    }
}
