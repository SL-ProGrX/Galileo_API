using Dapper;
using Microsoft.Data.SqlClient;
using Galileo.Models.ERROR;
using Galileo.Models.Security;
using System.Data;

namespace Galileo.DataBaseTier
{
    public class ParametrosDB
    {
        private readonly IConfiguration _config;

        public ParametrosDB(IConfiguration config)
        {
            _config = config;
        }

        public ParametrosDto Parametros_Obtener()
        {
            ParametrosDto param = new ParametrosDto();
            try
            {
                using (var connection = new SqlConnection(_config.GetConnectionString("DefaultConnString")))
                {
                    var query = "SELECT * FROM US_PARAMETROS";
                    param = connection.Query<ParametrosDto>(query).FirstOrDefault() ?? new ParametrosDto();
                }
            }
            catch (Exception ex)
            {
                _ = ex.Message;
            }
            return param;
        }

        public ErrorDto Parametros_Insertar(ParametrosDto request, string actor)
        {
            ErrorDto resp = new ErrorDto();
            try
            {
                using (var connection = new SqlConnection(_config.GetConnectionString("DefaultConnString")))
                {
                    connection.Open();
                    using var transaction = connection.BeginTransaction();
                    var anterior = connection.QuerySingleOrDefault<ParametrosDto>(
                        "SELECT * FROM dbo.US_PARAMETROS WITH (UPDLOCK, HOLDLOCK)", transaction: transaction);
                    var procedure = "[spPGX_W_Parametros_Insertar]";
                    var values = new
                    {
                        ID_PARAMETRO = request.ID_PARAMETRO,
                        KEY_LENMIN = request.KEY_LENMIN,
                        KEY_LENMAX = request.KEY_LENMAX,
                        KEY_RENEW_DAY = request.KEY_RENEW_DAY,
                        KEY_REMAIN_DAYS = request.KEY_REMAIN_DAYS,
                        KEY_HISTORY = request.KEY_HISTORY,
                        TIME_LOCK = request.TIME_LOCK,
                        KEY_INTENTOS = request.KEY_INTENTOS,
                        KEY_CAPCHAR = request.KEY_CAPCHAR,
                        KEY_SIMCHAR = request.KEY_SIMCHAR,
                        KEY_NUMCHAR = request.KEY_NUMCHAR,
                        TFA_IND = request.TFA_IND,
                        TFA_METODO = request.TFA_METODO,

                    };

                    connection.Execute(procedure, values, transaction, commandType: CommandType.StoredProcedure);
                    const string bitacora = """
                        INSERT INTO dbo.US_Bitacora
                            (Cod_Empresa, Usuario, Fecha_Hora, Modulo, Movimiento, Detalle, APP_NOMBRE)
                        VALUES
                            (0, @Usuario, GETDATE(), '13', 'MODIFICA - WEB', @Detalle, 'ProGrX_WEB');
                        """;
                    connection.Execute(bitacora, new
                    {
                        Usuario = actor,
                        Detalle = CrearDetalleBitacora(anterior, request),
                    }, transaction);
                    transaction.Commit();
                    resp.Code = 0;
                    resp.Description = "Ok";
                }
            }
            catch (Exception ex)
            {
                resp.Code = -1;
                resp.Description = ex.Message;
            }
            return resp;
        }

        private static string CrearDetalleBitacora(ParametrosDto? anterior, ParametrosDto actual)
        {
            var cambios = new List<string>();
            if (anterior == null || anterior.KEY_LENMIN != actual.KEY_LENMIN) cambios.Add("longitud mínima");
            if (anterior == null || anterior.KEY_LENMAX != actual.KEY_LENMAX) cambios.Add("longitud máxima");
            if (anterior == null || anterior.KEY_RENEW_DAY != actual.KEY_RENEW_DAY) cambios.Add("renovación");
            if (anterior == null || anterior.KEY_REMAIN_DAYS != actual.KEY_REMAIN_DAYS) cambios.Add("aviso de vencimiento");
            if (anterior == null || anterior.KEY_HISTORY != actual.KEY_HISTORY) cambios.Add("historial");
            if (anterior == null || anterior.TIME_LOCK != actual.TIME_LOCK) cambios.Add("tiempo de bloqueo");
            if (anterior == null || anterior.KEY_INTENTOS != actual.KEY_INTENTOS) cambios.Add("intentos");
            if (anterior == null || anterior.KEY_CAPCHAR != actual.KEY_CAPCHAR) cambios.Add("mayúsculas");
            if (anterior == null || anterior.KEY_SIMCHAR != actual.KEY_SIMCHAR) cambios.Add("símbolos");
            if (anterior == null || anterior.KEY_NUMCHAR != actual.KEY_NUMCHAR) cambios.Add("números");

            var detalle = $"Parámetros de Seguridad: 2FA {(actual.TFA_IND == true ? "activo" : "inactivo")}, método {actual.TFA_METODO}";
            return cambios.Count == 0 ? detalle : $"{detalle}. Cambios: {string.Join(", ", cambios)}";
        }




    }
}
