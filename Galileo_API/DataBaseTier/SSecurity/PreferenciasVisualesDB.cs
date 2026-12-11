using System.Data;
using Dapper;
using Galileo.Models.ERROR;
using Galileo.Models.Auth;
using Galileo.Models.Security;
using Microsoft.Data.SqlClient;

namespace Galileo.DataBaseTier
{
    public sealed class PreferenciasVisualesDB
    {
        private readonly IConfiguration _config;
        private readonly string _aplicacion;

        public PreferenciasVisualesDB(IConfiguration config, bool esSSecurity = false)
        {
            _config = config;
            _aplicacion = esSSecurity ? AuthApplications.SSecurity : AuthApplications.Galileo;
        }

        public ErrorDto<PreferenciasVisualesDto> Obtener(int userId)
        {
            var response = new ErrorDto<PreferenciasVisualesDto>();

            if (userId <= 0)
            {
                response.Code = -1;
                response.Description = "El usuario es requerido.";
                return response;
            }

            try
            {
                using var connection = new SqlConnection(
                    _config.GetConnectionString("DefaultConnString"));

                response.Result = connection.QueryFirstOrDefault<PreferenciasVisualesDto>(
                    "spSEG_W_GalileoPreferenciasVisuales_Obtener",
                    new { UserId = userId, Aplicacion = _aplicacion },
                    commandType: CommandType.StoredProcedure
                );

                response.Code = 0;
                response.Description = "Ok";
                return response;
            }
            catch (Exception ex)
            {
                response.Code = -1;
                response.Description = ex.Message;
                return response;
            }
        }

        public ErrorDto GuardarInicial(int userId, PreferenciasVisualesDto preferencias)
        {
            try
            {
                using var connection = new SqlConnection(
                    _config.GetConnectionString("DefaultConnString"));

                var inserted = connection.QuerySingle<int>(
                    "spSEG_W_GalileoPreferenciasVisuales_GuardarInicial",
                    new
                    {
                        UserId = userId,
                        Aplicacion = _aplicacion,
                        preferencias.Preset,
                        preferencias.Primary,
                        preferencias.SurfaceLight,
                        preferencias.SurfaceDark,
                        preferencias.DarkTheme,
                        preferencias.MenuMode,
                        preferencias.FontSize,
                    },
                    commandType: CommandType.StoredProcedure);

                return new ErrorDto
                {
                    Code = inserted == 1 ? 0 : 1,
                    Description = inserted == 1 ? "Ok" : "El usuario ya tiene preferencias guardadas.",
                };
            }
            catch (Exception ex)
            {
                return new ErrorDto { Code = -1, Description = ex.Message };
            }
        }

        public ErrorDto Guardar(
            int userId,
            PreferenciasVisualesDto preferencias)
        {
            var response = new ErrorDto();

            if (userId <= 0 || preferencias is null)
            {
                response.Code = -1;
                response.Description = "Los datos de preferencias no son válidos.";
                return response;
            }

            try
            {
                using var connection = new SqlConnection(
                    _config.GetConnectionString("DefaultConnString"));

                connection.Execute(
                    "spSEG_W_GalileoPreferenciasVisuales_Guardar",
                    new
                    {
                        UserId = userId,
                        Aplicacion = _aplicacion,
                        preferencias.Preset,
                        preferencias.Primary,
                        preferencias.SurfaceLight,
                        preferencias.SurfaceDark,
                        preferencias.DarkTheme,
                        preferencias.MenuMode,
                        preferencias.FontSize,
                    },
                    commandType: CommandType.StoredProcedure
                );

                response.Code = 0;
                response.Description = "Ok";
                return response;
            }
            catch (Exception ex)
            {
                response.Code = -1;
                response.Description = ex.Message;
                return response;
            }
        }
    }
}
