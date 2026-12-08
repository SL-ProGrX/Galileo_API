using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models;
using Galileo.Models.ERROR;
using System.Diagnostics;
using Galileo_API.Models.ProGrX.Cajas;
using Microsoft.Data.SqlClient;
using System.Data;

namespace Galileo_API.DataBaseTier.ProGrX.Cajas
{
    public class FrmCajasAccesosDb
    {
        private readonly IConfiguration _config;

        public FrmCajasAccesosDb(IConfiguration config) => _config = config;

        /// <summary>
        /// Obtiene cajas disponibles
        /// </summary>
        public ErrorDto<List<DropDownListaGenericaModel>> Cajas_Apertura_Obtener(int CodEmpresa, string usuario, bool cierreActivo = false)
        {
            string stringConn = new PortalDB(_config).ObtenerDbConnStringEmpresa(CodEmpresa);

            var response = new ErrorDto<List<DropDownListaGenericaModel>>
            {
                Code = 0,
                Result = []
            };

            try
            {
                using var connection = new SqlConnection(stringConn);
                response.Result = Cajas_Accesos_Disponibles_Obtener(connection, usuario, cierreActivo);
            }
            catch (Exception ex)
            {
                response.Code = -1;
                response.Description = ex.Message;
                response.Result = null;
            }

            return response;
        }

        /// <summary>Selecciona cajas para acceso normal o cierre según el formulario origen.</summary>
        private static List<DropDownListaGenericaModel> Cajas_Accesos_Disponibles_Obtener(SqlConnection connection, string usuario, bool cierreActivo)
        {
            var query = cierreActivo ? "spCajas_CierreCajasDisponibles" : "spCajas_AperturaCajasDisponibles";

            return connection.Query(query, new { Usuario = usuario }, commandType: CommandType.StoredProcedure)
                .Select(row => new DropDownListaGenericaModel
                {
                    item = row.IdX,
                    descripcion = row.ItmX
                }).ToList();
        }

        /// <summary>
        /// Abre caja para el usuario
        /// </summary>
        public ErrorDto<CajasAperturaDto> Cajas_AbreCaja(int codEmpresa, string codCaja, string usuario, string clave, string appVersion = "")
        {
            string stringConn = new PortalDB(_config).ObtenerDbConnStringEmpresa(codEmpresa);

            var response = new ErrorDto<CajasAperturaDto>
            {
                Code = 0,
                Description = "Ok",
                Result = null
            };

            try
            {
                using var connection = new SqlConnection(stringConn);

                var claveCifrada =
                    Galileo.DataBaseTier.ProGrX.Cajas.FrmCajasAperturaDb
                        .FxStringCifrado(clave);

                var sqlValidar = @"
                SELECT COUNT(*) 
                FROM cajas_usuarios 
                WHERE usuario = @Usuario 
                  AND cod_caja = @CodCaja
                  AND contrasena = @ClaveCifrada";

                int aceptado = connection.ExecuteScalar<int>(sqlValidar, new
                {
                    Usuario = usuario,
                    ClaveCifrada = claveCifrada,
                    CodCaja = codCaja
                });

                if (aceptado <= 0)
                {
                    response.Code = -2;
                    var sinClave = connection.ExecuteScalar<int>(
                        Galileo.DataBaseTier.ProGrX.Cajas.FrmCajasAperturaDb.QueryClaveSinDefinir,
                        new { Usuario = usuario, CodCaja = codCaja });
                    response.Description = sinClave > 0
                        ? Galileo.DataBaseTier.ProGrX.Cajas.FrmCajasAperturaDb.MensajeClaveSinDefinir
                        : "No se encuentra autorizado para utilizar esta caja.";
                    return response;
                }

                var result = connection.QueryFirstOrDefault<CajasAperturaDto>(
                    "spCajas_AbreCaja",
                    new
                    {
                        Caja = codCaja,
                        Usuario = usuario,
                        AppVersion = string.IsNullOrWhiteSpace(appVersion) ? string.Empty : appVersion,
                    },
                    commandType: CommandType.StoredProcedure);

                if (result == null)
                {
                    response.Code = -2;
                    response.Description = "No existe Apertura Disponible para esta caja o se encuentra en uso por otro usuario.";
                    return response;
                } else
                {
                    response.Result = result;
                }
                response.Description = "Ok";
                response.Code = 0;
            }
            catch (SqlException ex)
            {
                Debug.WriteLine(ex);
                response.Code = -1;
                response.Description = ex.Message;
                response.Result = null;
            }

            return response;
        }

    }
}
