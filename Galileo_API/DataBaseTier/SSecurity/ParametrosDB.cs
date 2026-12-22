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

        public ErrorDto Parametros2FaActualizar(Parametros2FaRequest request, string actor)
        {
            try
            {
                using var connection = new SqlConnection(_config.GetConnectionString("DefaultConnString"));
                connection.Open();
                using var transaction = connection.BeginTransaction();
                var anterior = connection.QuerySingle<ParametrosDto>(
                    "SELECT * FROM dbo.US_PARAMETROS WITH (UPDLOCK, HOLDLOCK)", transaction: transaction);
                var actual = new ParametrosDto
                {
                    TFA_IND = request.TFA_IND ?? anterior.TFA_IND,
                    TFA_METODO = request.TFA_METODO ?? anterior.TFA_METODO,
                    APP_HABILITADA = request.APP_HABILITADA ?? anterior.APP_HABILITADA,
                };
                var updated = connection.QuerySingle<int>("""
                    DECLARE @Actualizados TABLE (ID_PARAMETRO int NOT NULL);
                    UPDATE dbo.US_PARAMETROS SET TFA_IND = @TFA_IND, TFA_METODO = @TFA_METODO,
                        APP_HABILITADA = @APP_HABILITADA
                    OUTPUT INSERTED.ID_PARAMETRO INTO @Actualizados
                    WHERE ID_PARAMETRO = @Id;
                    SELECT COUNT(*) FROM @Actualizados;
                    """, new { actual.TFA_IND, actual.TFA_METODO, actual.APP_HABILITADA, Id = anterior.ID_PARAMETRO }, transaction);
                if (updated != 1) throw new InvalidOperationException("No fue posible actualizar los parámetros de 2FA.");
                var cambios = new List<string>();
                if (anterior.TFA_IND != actual.TFA_IND) cambios.Add(actual.TFA_IND == true ? "2FA activo" : "2FA inactivo");
                if (anterior.TFA_METODO != actual.TFA_METODO) cambios.Add($"método {actual.TFA_METODO}");
                if (anterior.APP_HABILITADA != actual.APP_HABILITADA)
                    cambios.Add(actual.APP_HABILITADA == true ? "autenticación por app habilitada" : "autenticación por app deshabilitada; contingencia MAIL");
                if (cambios.Count > 0)
                    connection.Execute("""
                        INSERT INTO dbo.US_Bitacora (Cod_Empresa, Usuario, Fecha_Hora, Modulo, Movimiento, Detalle, APP_NOMBRE)
                        VALUES (0, @actor, GETDATE(), '13', 'MODIFICA - WEB', @detalle, 'ProGrX_WEB')
                        """, new { actor, detalle = "Parámetros de Seguridad: " + string.Join(", ", cambios) }, transaction);
                transaction.Commit();
                return new ErrorDto { Code = 0, Description = "Ok" };
            }
            catch (Exception ex)
            {
                return new ErrorDto { Code = -1, Description = ex.Message };
            }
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
                    if (request.APP_HABILITADA.HasValue)
                    {
                        var actualizados = connection.QuerySingle<int>("""
                            DECLARE @Actualizados TABLE (ID_PARAMETRO int NOT NULL);
                            UPDATE dbo.US_PARAMETROS SET APP_HABILITADA = @Habilitada
                            OUTPUT INSERTED.ID_PARAMETRO INTO @Actualizados
                            WHERE ID_PARAMETRO = @Id;
                            SELECT COUNT(*) FROM @Actualizados;
                            """,
                            new { Habilitada = request.APP_HABILITADA.Value, Id = request.ID_PARAMETRO }, transaction);
                        if (actualizados != 1) throw new InvalidOperationException("No fue posible actualizar la autenticación por app.");
                    }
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
            var campos = new (string Nombre, int? Anterior, int? Actual)[]
            {
                ("longitud mínima", anterior?.KEY_LENMIN, actual.KEY_LENMIN),
                ("longitud máxima", anterior?.KEY_LENMAX, actual.KEY_LENMAX),
                ("renovación", anterior?.KEY_RENEW_DAY, actual.KEY_RENEW_DAY),
                ("aviso de vencimiento", anterior?.KEY_REMAIN_DAYS, actual.KEY_REMAIN_DAYS),
                ("historial", anterior?.KEY_HISTORY, actual.KEY_HISTORY),
                ("tiempo de bloqueo", anterior?.TIME_LOCK, actual.TIME_LOCK),
                ("intentos", anterior?.KEY_INTENTOS, actual.KEY_INTENTOS),
                ("mayúsculas", anterior?.KEY_CAPCHAR, actual.KEY_CAPCHAR),
                ("símbolos", anterior?.KEY_SIMCHAR, actual.KEY_SIMCHAR),
                ("números", anterior?.KEY_NUMCHAR, actual.KEY_NUMCHAR),
            };
            var cambios = campos
                .Where(campo => anterior == null || campo.Anterior != campo.Actual)
                .Select(campo => campo.Nombre)
                .ToList();

            var detalle = $"Parámetros de Seguridad: 2FA {(actual.TFA_IND == true ? "activo" : "inactivo")}, método {actual.TFA_METODO}";
            if (actual.APP_HABILITADA.HasValue && anterior?.APP_HABILITADA != actual.APP_HABILITADA)
                cambios.Add(actual.APP_HABILITADA.Value ? "autenticación por app habilitada" : "autenticación por app deshabilitada; contingencia MAIL");
            return cambios.Count == 0 ? detalle : $"{detalle}. Cambios: {string.Join(", ", cambios)}";
        }




    }
}
