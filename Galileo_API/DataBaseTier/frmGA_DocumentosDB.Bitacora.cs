using Dapper;
using Microsoft.Data.SqlClient;
using Galileo.Models.ERROR;
using Galileo.Models.GA;
using System.Data;

namespace Galileo.DataBaseTier
{
    /// <summary>Bitácora (GA_Log), restauración de respaldos y almacenamiento.</summary>
    public partial class FrmGaDocumentosDb
    {
        private const string MovimientoVisualiza = "F00";
        private const string MovimientoRegistra = "F01";
        private const string MovimientoElimina = "F03";
        /// <summary>
        /// GA_Log exige un UserId de GA_Users. Si el usuario de ProGrX no existe ahí se usa esta cuenta
        /// de servicio; RegistroUsuario conserva siempre el usuario real.
        /// </summary>
        private const string ClaveUserIdRespaldo = "GaBitacora:UserIdRespaldo";
        private const string AvisoBitacora = " No se pudo registrar el movimiento en la bitácora.";

        private static string ConAvisoBitacora(string mensaje, bool registrada)
        {
            return registrada ? mensaje : mensaje + AvisoBitacora;
        }

        /// <summary>
        /// Registra en GA_Log. Un fallo aquí no revierte la operación ya realizada: devuelve false.
        /// </summary>
        private bool RegistrarBitacora(SqlConnection connection, string movimiento, string detalle,
            long fileId, string usuario)
        {
            try
            {
                var userId = connection.QueryFirstOrDefault<int?>(
                    "SELECT UserId FROM dbo.GA_Users WHERE UserName = @usuario", new { usuario })
                    ?? _config.GetValue<int?>(ClaveUserIdRespaldo);
                if (userId is null)
                    return false;

                connection.Execute(
                    "dbo.SPGA_BitacoraInsertar",
                    new
                    {
                        MovTypeId = movimiento,
                        Detalle = detalle,
                        RegistroFecha = DateTime.Now,
                        RegistroUsuario = usuario,
                        FileId = fileId,
                        UserId = userId.Value
                    },
                    commandType: CommandType.StoredProcedure);
                return true;
            }
            catch (SqlException)
            {
                return false;
            }
        }

        private static bool ArchivoEsDeEmpresa(SqlConnection connection, int codEmpresa, long fileId)
        {
            // Un archivo eliminado se reconoce por su número original en el respaldo.
            return connection.QuerySingle<int>(@"
                SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.GA_Files WHERE FileId = @fileId AND EmpresaId = @codEmpresa)
                              OR EXISTS (SELECT 1 FROM dbo.GA_Files_Backup WHERE FileIdOriginal = @fileId AND EmpresaId = @codEmpresa)
                            THEN 1 ELSE 0 END", new { fileId, codEmpresa }) == 1;
        }

        public ErrorDto Documentos_RegistrarConsulta(int CodEmpresa, GaDocumentoMovimientoRequest request)
        {
            try
            {
                using var connection = new SqlConnection(_config.GetConnectionString(connectionStringName));
                var fileId = request.fileid ?? 0;
                if (!ArchivoEsDeEmpresa(connection, CodEmpresa, fileId))
                    return new ErrorDto { Code = -2, Description = "El documento no existe para esta empresa." };

                var registrada = RegistrarBitacora(connection, MovimientoVisualiza, "Visualiza Documento",
                    fileId, NormalizarTexto(request.usuario));
                return new ErrorDto { Code = registrada ? 0 : -1, Description = registrada ? "Ok" : AvisoBitacora.Trim() };
            }
            catch (Exception ex)
            {
                return new ErrorDto { Code = -1, Description = ex.Message };
            }
        }

        public ErrorDto<List<GaDocumentoBitacoraDto>> Documentos_Bitacora_Obtener(int CodEmpresa, long fileId)
        {
            var resp = new ErrorDto<List<GaDocumentoBitacoraDto>> { Code = 0 };
            try
            {
                using var connection = new SqlConnection(_config.GetConnectionString(connectionStringName));
                resp.Result = ArchivoEsDeEmpresa(connection, CodEmpresa, fileId)
                    ? connection.Query<GaDocumentoBitacoraDto>("dbo.SPGA_BitacoraDocumentoObtener",
                        new { FileId = fileId }, commandType: CommandType.StoredProcedure).ToList()
                    : new List<GaDocumentoBitacoraDto>();
            }
            catch (Exception ex)
            {
                resp.Code = -1;
                resp.Description = ex.Message;
                resp.Result = null;
            }
            return resp;
        }

        /// <summary>
        /// Devuelve un documento del respaldo a GA_Files. request.fileid es el FileId del respaldo.
        /// </summary>
        public ErrorDto Documentos_Restaurar(int CodEmpresa, GaDocumentoMovimientoRequest request)
        {
            try
            {
                using var connection = new SqlConnection(_config.GetConnectionString(connectionStringName));
                var (codigo, fileId) = connection.QuerySingle<(int Code, long FileId)>(
                    "dbo.spGA_RestaurarDocumento",
                    new { BackupFileId = request.fileid ?? 0, EmpresaId = CodEmpresa },
                    commandType: CommandType.StoredProcedure);

                if (codigo != 0)
                    return new ErrorDto
                    {
                        Code = codigo,
                        Description = codigo == -3
                            ? "Ya existe un documento del mismo tipo con estas referencias. Elimínelo antes de restaurar."
                            : "El archivo eliminado ya no está disponible. Actualice la lista."
                    };

                var registrada = RegistrarBitacora(connection, MovimientoRegistra, "Restaura Documento",
                    fileId, NormalizarTexto(request.usuario));
                return new ErrorDto
                {
                    Code = 0,
                    Description = ConAvisoBitacora("Documento restaurado correctamente.", registrada)
                };
            }
            catch (Exception ex)
            {
                return new ErrorDto { Code = -1, Description = ex.Message };
            }
        }

        /// <summary>
        /// Mide el espacio ocupado por la empresa. Sin filas cuando la empresa no tiene archivos.
        /// </summary>
        public ErrorDto<GaAlmacenamientoDto> Almacenamiento_Obtener(int CodEmpresa)
        {
            var resp = new ErrorDto<GaAlmacenamientoDto> { Code = 0 };
            try
            {
                // El SP con @EmpresaId nulo devuelve todas las empresas: no permitirlo.
                if (CodEmpresa <= 0)
                    return new ErrorDto<GaAlmacenamientoDto> { Code = -1, Description = "CodEmpresa requerido." };

                using var connection = new SqlConnection(_config.GetConnectionString(connectionStringName));
                resp.Result = connection.QueryFirstOrDefault<GaAlmacenamientoDto>(
                    "dbo.spGA_Empresa_Almacenamiento", new { EmpresaId = CodEmpresa },
                    commandType: CommandType.StoredProcedure);
            }
            catch (Exception ex)
            {
                resp.Code = -1;
                resp.Description = ex.Message;
                resp.Result = null;
            }
            return resp;
        }
    }
}
