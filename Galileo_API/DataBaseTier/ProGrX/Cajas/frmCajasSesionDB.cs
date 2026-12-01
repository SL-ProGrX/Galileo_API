using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo.Models.ProGrX.Cajas;
using Galileo.Models.Security;
using Microsoft.Data.SqlClient;
using Sinpe_TFT;
using System.Data;
namespace Galileo_API.DataBaseTier.ProGrX.Cajas
{
    public class FrmCajasSesionDb
    {
        private readonly PortalDB _portalDb;
        private readonly MProGrXAuxiliarDB _AuxiliarDB;
        private readonly MSecurityMainDb _Security_MainDB;
        private readonly PerfilUsuarioDB _perfilUsuarioDB;
        private readonly MCajas _mCajas;

        public FrmCajasSesionDb(IConfiguration config)
        {
            _portalDb = new PortalDB(config);
            _AuxiliarDB = new MProGrXAuxiliarDB(config); 
            _Security_MainDB = new MSecurityMainDb(config);
            _perfilUsuarioDB = new PerfilUsuarioDB(config);
            _mCajas = new MCajas(config);
        }

        /// <summary>
        /// Consulta la sesión indicada o recupera la sesión activa del contexto de caja.
        /// </summary>
        /// <param name="connection">Conexión activa a la empresa.</param>
        /// <param name="sesionId">Identificador de la sesión almacenada en el cliente.</param>
        /// <param name="caja">Código de la caja abierta.</param>
        /// <param name="usuario">Usuario que opera la caja.</param>
        /// <param name="apertura">Número de apertura vigente.</param>
        /// <param name="identificacion">Identificación de respaldo para localizar la sesión.</param>
        /// <returns>Datos de la sesión encontrada; de lo contrario, null.</returns>
        private static CajasSesionDto? ConsultarSesion(
            SqlConnection connection,
            int sesionId,
            string caja,
            string usuario,
            int apertura,
            string identificacion)
        {
            if (sesionId <= 0)
            {
                const string sqlSesionActiva = @"
                    SELECT TOP 1 *
                    FROM CAJAS_SESION
                    WHERE cod_usuario = @Usuario
                      AND estado = 1
                      AND (@Caja = '' OR cod_caja = @Caja)
                      AND (@Apertura <= 0 OR cod_apertura = @Apertura)
                    ORDER BY id_sesion DESC";

                var sesionActiva = connection.QueryFirstOrDefault<CajasSesionDto>(
                    sqlSesionActiva,
                    new { Usuario = usuario, Caja = caja, Apertura = apertura });

                if (sesionActiva != null)
                {
                    return sesionActiva;
                }
            }

            var parameters = new DynamicParameters();
            parameters.Add("@SesionId", sesionId, DbType.Int32);
            parameters.Add("@Caja", caja, DbType.String);
            parameters.Add("@Usuario", usuario, DbType.String);
            parameters.Add("@Apertura", apertura, DbType.Int32);

            var result = connection.QueryFirstOrDefault<CajasSesionDto>(
                "spCajas_Sesion_Info",
                parameters,
                commandType: CommandType.StoredProcedure);

            if (result == null && !string.IsNullOrWhiteSpace(identificacion))
            {
                const string sql = @"
                    SELECT TOP 1 *
                    FROM CAJAS_SESION
                    WHERE cod_usuario = @Usuario
                      AND estado = 1
                      AND identificacion = @Identificacion";

                result = connection.QueryFirstOrDefault<CajasSesionDto>(
                    sql,
                    new { Usuario = usuario, Identificacion = identificacion });
            }

            return result;
        }

        /// <summary>
        /// Obtiene los datos de la sesión de cajas.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="sesionId"></param>
        /// <param name="caja"></param>
        /// <param name="usuario"></param>
        /// <param name="apertura"></param>
        /// <param name="identificacion"></param>
        /// <returns></returns>
        public ErrorDto<CajasSesionDto> Cajas_Sesion_Obtener(
            int codEmpresa,
            int sesionId,
            string caja,
            string usuario,
            int apertura,
            string identificacion)
        {
            var response = DbHelper.WithConn(_portalDb, codEmpresa, connection =>
            {
                return ConsultarSesion(connection, sesionId, caja, usuario, apertura, identificacion);
            });

            if (response.Code == 0 && response.Result == null)
            {
                response.Code = -2;
                response.Description = "No se encontró sesión activa.";
            }

            return new ErrorDto<CajasSesionDto>
            {
                Code = response.Code,
                Description = response.Description,
                Result = response.Result
            };
        }

        private static int ObtenerAperturaActiva(SqlConnection connection, string caja)
        {
            const string sqlApertura = @"
                SELECT TOP 1 cod_apertura
                FROM cajas_aperturas_main
                WHERE cod_caja = @Caja
                  AND estado = 'A'";

            return connection.QueryFirstOrDefault<int>(
                sqlApertura,
                new { Caja = caja }
            );
        }

        private static int IniciarSesionCaja(
            SqlConnection connection,
            string caja,
            string usuario,
            int apertura,
            int tipoId,
            string cedula,
            string nombre)
        {
            int aperturaActiva = apertura > 0 ? apertura : ObtenerAperturaActiva(connection, caja);

            var parameters = new DynamicParameters();
            parameters.Add("@Caja", caja, DbType.String);
            parameters.Add("@Usuario", usuario, DbType.String);
            parameters.Add("@Apertura", aperturaActiva, DbType.Int32);
            parameters.Add("@TipoId", tipoId, DbType.Int32);
            parameters.Add("@Identificacion", cedula, DbType.String);
            parameters.Add("@Nombre", nombre, DbType.String);

            return connection.QueryFirstOrDefault<int>(
                "spCajas_Sesion_Inicia",
                parameters,
                commandType: CommandType.StoredProcedure);
        }

        /// <summary>
        /// Impide iniciar una sesion de Cajas para la identificacion del propio usuario
        /// y registra el intento en bitacora.
        /// </summary>
        private ErrorDto? ValidarSesionPropia(
            int codEmpresa, string usuario, string cedula, string clienteId)
        {
            if (string.IsNullOrWhiteSpace(usuario) || string.IsNullOrWhiteSpace(cedula))
            {
                return DbHelper.ErrorResponse(
                    "Debe indicar el usuario y la identificaci&oacute;n para iniciar la sesi&oacute;n de Cajas.",
                    -2);
            }

            var perfil = _perfilUsuarioDB.UsuarioPerfilConsultar(usuario);

            if (perfil.Code != 0 || perfil.Result == null ||
                string.IsNullOrWhiteSpace(perfil.Result.Identificacion))
            {
                return DbHelper.ErrorResponse(
                    "No fue posible verificar la identificaci&oacute;n del usuario de sesión.",
                    -2);
            }

            var identificacionUsuario = perfil.Result.Identificacion.Trim();

            var coincideCedula = string.Equals(
                cedula.Trim(),
                identificacionUsuario,
                StringComparison.OrdinalIgnoreCase);

            var coincideCliente = string.Equals(
                clienteId.Trim(),
                identificacionUsuario,
                StringComparison.OrdinalIgnoreCase);

            if (!coincideCedula && !coincideCliente)
            {
                return null; // Puede continuar.
            }

            var registro = _Security_MainDB.Bitacora(new BitacoraInsertarDto
            {
                EmpresaId = codEmpresa,
                Usuario = usuario,
                Modulo = 5,
                Movimiento = "BS",
                DetalleMovimiento =
                    $"Intento de registrar en Cajas movimientos a su favor. " +
                    $"Usuario: {usuario}, Identificacion: {identificacionUsuario}"
            });

            if (registro.Code != 0)
            {
                return DbHelper.ErrorResponse(
                    "Se bloque&oacute; el inicio de sesi&oacute;n, pero no fue posible registrar el intento en bit&aacute;cora.",
                    -2);
            }

            return DbHelper.ErrorResponse(
                "No se pueden realizar transacciones a su misma cuenta!",
                -2);
        }

        /// <summary>
        /// Inicia la sesion de la caja
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="usuario"></param>
        /// <param name="request"></param>
        /// <returns></returns>
        public ErrorDto Cajas_Sesion_Inicia(int codEmpresa, string usuario, CajasSesionIniciaRequestDto request)
        {
            var validacion = ValidarSesionPropia(
                codEmpresa, usuario, request.cedula, request.clienteId);

            if (validacion is not null)
                return validacion;

            // La apertura pudo cerrarse (cierre normal o forzado) con la pantalla abierta.
            if (request.apertura > 0 &&
                _mCajas.fxCajasAperturaEstado(codEmpresa, request.caja, request.apertura) == "C")
            {
                return DbHelper.ErrorResponse(
                    $"- La apertura ..:{request.apertura} de esta caja ha sido cerrada!",
                    -2);
            }

            var response = DbHelper.WithConn(_portalDb, codEmpresa, connection =>
                IniciarSesionCaja(
                    connection,
                    request.caja,
                    usuario,
                    request.apertura,
                    request.tipoId,
                    request.cedula.Trim(),
                    request.nombre));

            return response.Code == 0
                ? new ErrorDto
                {
                    Code = response.Result,
                    Description = response.Description
                }
                : DbHelper.ErrorResponse(
                    response.Description ?? "No fue posible iniciar la sesión de Cajas.");
        }

        private static CajasSesionFinalizaResultDto EjecutarFinalizacionSesion(SqlConnection connection, int sesionId, string usuario)
        {
            var parameters = new DynamicParameters();
            parameters.Add("@SesionId", sesionId, DbType.Int32);
            parameters.Add("@Usuario", usuario, DbType.String);

            return connection.QueryFirstOrDefault<CajasSesionFinalizaResultDto>(
                "spCajas_Sesion_Finaliza",
                parameters,
                commandType: CommandType.StoredProcedure
            ) ?? new CajasSesionFinalizaResultDto();
        }

        /// <summary>
        /// Finaliza la sesión de la caja.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="sesionId"></param>
        /// <param name="usuario"></param>
        /// <returns></returns>
        public ErrorDto<CajasSesionFinalizaResultDto> Cajas_Sesion_Finaliza(int codEmpresa, int sesionId, string usuario)
        {
            return DbHelper.WithConn(_portalDb, codEmpresa, connection =>
            {
                return EjecutarFinalizacionSesion(connection, sesionId, usuario);
            });
        }

        /// <summary>
        /// Obtiene los movimientos registrados en la sesión de caja.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="sesionId"></param>
        /// <returns></returns>
        public ErrorDto<List<CajasSesionMovimientosDto>> Cajas_Sesion_Movimientos(int codEmpresa, int sesionId)
        {
            return DbHelper.WithConn(_portalDb, codEmpresa, connection =>
            {
                var parameters = new DynamicParameters();
                parameters.Add("@SesionId", sesionId, DbType.Int32);

                return connection.Query<CajasSesionMovimientosDto>(
                    "spCajas_Sesion_Aplicaciones",
                    parameters,
                    commandType: CommandType.StoredProcedure
                ).ToList();
            });
        }

        /// <summary>
        /// Método para obtener los tipos de identificacion
        /// </summary>
        /// <param name="CodCliente"></param>
        /// <returns></returns>
        public ErrorDto<List<DropDownListaGenericaModel>> TiposIdentificacion_Obtener(int CodCliente)
        {
            return _AuxiliarDB.TiposIdentificacion_Obtener(CodCliente);
        }
    }

}
