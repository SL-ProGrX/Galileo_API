using Dapper;
using Microsoft.Data.SqlClient;
using Galileo.Models.ERROR;
using Galileo.Models.GA;
using System.Data;

namespace Galileo.DataBaseTier
{
    public partial class FrmGaDocumentosDb
    {
        private readonly IConfiguration _config;
        private const string connectionStringName = "GAConnString";
        private const int LargoMaximoNotas = 1000;

        public FrmGaDocumentosDb(IConfiguration config)
        {
            _config = config;
        }

        /// <summary>
        /// Obtiene los tipos de documentos
        /// </summary>
        /// <param name="CodEmpresa"></param>
        /// <param name="Usuario"></param>
        /// <param name="Modulo"></param>
        /// <returns></returns>
        public ErrorDto<List<TiposDocumentosArchivosDto>> TiposDocumentos_Obtener(int CodEmpresa, string Usuario, string Modulo)
        {
            var resp = new ErrorDto<List<TiposDocumentosArchivosDto>>();
            try
            {
                using (var connection = new SqlConnection(_config.GetConnectionString(connectionStringName)))
                {
                    var procedure = "[spGA_Interface_Tipos_Documentos]";
                    var values = new
                    {
                        Empresa = CodEmpresa,
                        Usuario = Usuario,
                        Modulo = Modulo
                    };
                    resp.Result = connection.Query<TiposDocumentosArchivosDto>(procedure, values, commandType: CommandType.StoredProcedure).ToList();
                }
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
        /// Registra un documento y valida la combinación de empresa, módulo, tipo y llaves.
        /// </summary>
        /// <param name="CodEmpresa"></param>
        /// <param name="data"></param>
        /// <returns></returns>
        public ErrorDto Documentos_Insertar(int CodEmpresa, DocumentosArchivoDto data)
        {
            ErrorDto resp = new ErrorDto();
            var bitacoraRegistrada = true;
            try
            {
                if (data is null)
                    return new ErrorDto { Code = -1, Description = "Debe indicar el documento." };

                NormalizarDocumento(data);
                if (CodEmpresa <= 0)
                    return new ErrorDto { Code = -1, Description = "Debe indicar una empresa válida." };

                data.empresaid = CodEmpresa.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (string.IsNullOrWhiteSpace(data.moduloid) || string.IsNullOrWhiteSpace(data.typeid)
                    || string.IsNullOrWhiteSpace(data.llave_01) || string.IsNullOrWhiteSpace(data.filename)
                    || data.filecontent is not { Length: > 0 })
                    return new ErrorDto
                    {
                        Code = -1,
                        Description = "Seleccione el tipo, indique la llave 01 y cargue un archivo con contenido."
                    };

                if (data.notas?.Length > LargoMaximoNotas)
                    return new ErrorDto
                    {
                        Code = -1,
                        Description = $"Las notas no pueden superar los {LargoMaximoNotas} caracteres."
                    };

                using (var connection = new SqlConnection(_config.GetConnectionString(connectionStringName)))
                {
                    string queryExist = @"
                        SELECT COUNT(*)
                        FROM GA_Files
                        WHERE EmpresaId = @EmpresaId
                          AND ModuloId = @ModuloId 
                          AND TypeId = @TipoId
                          AND Llave_01 = @Llave_01
                          AND ISNULL(Llave_02, '') = @Llave_02
                          AND ISNULL(Llave_03, '') = @Llave_03";
                    int count = connection.QuerySingle<int>(queryExist, new
                    {
                        EmpresaId = data.empresaid,
                        ModuloId = data.moduloid,
                        TipoId = data.typeid,
                        Llave_01 = data.llave_01,
                        Llave_02 = data.llave_02,
                        Llave_03 = data.llave_03
                    });
                    if (count > 0)
                    {
                        resp.Code = -2;
                        resp.Description = "Ya existe un documento del tipo seleccionado con estas referencias. " +
                            "Si el nuevo documento corresponde a otra referencia, indique su valor en la llave 02 o 03. " +
                            "El archivo nuevo no se guardó.";
                        return resp;
                    }


                    string query = @"
                INSERT INTO GA_Files (
                    EmpresaId, ModuloId, TypeId, Llave_01, Llave_02, Llave_03, FileType, FileName, FileContent, Vencimiento, 
                    FechaEmision, RegistroFecha, RegistroUsuario, Notas
                ) VALUES (
                    @EmpresaId, @ModuloId, @TypeId, @Llave_01, @Llave_02, @Llave_03, @FileType, @FileName, @FileContent, @Vencimiento, 
                    @FechaEmision, @RegistroFecha, @RegistroUsuario, @Notas
                );
                SELECT CAST(SCOPE_IDENTITY() AS bigint);";

                    using (var command = new SqlCommand(query, connection))
                    {

                        command.Parameters.AddWithValue("@EmpresaId", data.empresaid);
                        command.Parameters.AddWithValue("@ModuloId", data.moduloid);
                        command.Parameters.AddWithValue("@TypeId", data.typeid);
                        command.Parameters.AddWithValue("@Llave_01", data.llave_01);
                        command.Parameters.AddWithValue("@Llave_02", data.llave_02);
                        command.Parameters.AddWithValue("@Llave_03", data.llave_03);
                        command.Parameters.AddWithValue("@FileType", data.filetype);
                        command.Parameters.AddWithValue("@FileName", data.filename);
                        command.Parameters.AddWithValue("@FileContent", data.filecontent != null ? (object)data.filecontent : DBNull.Value); // Maneja datos binarios correctamente
                        command.Parameters.AddWithValue("@Vencimiento", DateTime.Parse(data.vencimiento, System.Globalization.CultureInfo.InvariantCulture));
                        command.Parameters.AddWithValue("@FechaEmision", DateTime.Parse(data.fechaemision, System.Globalization.CultureInfo.InvariantCulture));
                        command.Parameters.AddWithValue("@RegistroFecha", DateTime.Parse(data.registrofecha, System.Globalization.CultureInfo.InvariantCulture));
                        command.Parameters.AddWithValue("@RegistroUsuario", data.registrousuario);
                        command.Parameters.AddWithValue("@Notas", data.notas);

                        connection.Open();
                        var fileId = (long)command.ExecuteScalar();
                        bitacoraRegistrada = RegistrarBitacora(connection, MovimientoRegistra,
                            "Insercion de documento", fileId, data.registrousuario);
                    }
                }

                resp.Code = 0; // �xito
                resp.Description = ConAvisoBitacora("Datos insertados correctamente.", bitacoraRegistrada);
            }
            catch (Exception ex)
            {
                resp.Code = -1;
                resp.Description = ex.Message;
            }

            return resp;
        }

        /// <summary>
        /// Obtiene los documentos
        /// </summary>
        /// <param name="filtros"></param>
        /// <returns></returns>
        public List<DocumentosArchivoDto> Documentos_Obtener(GaDocumento filtros)
        {
            List<DocumentosArchivoDto> resp = new List<DocumentosArchivoDto>();
            try
            {
                using (var connection = new SqlConnection(_config.GetConnectionString(connectionStringName)))
                {
                    var (condicion, parameters) = CondicionPorLlaves(filtros);
                    resp = connection.Query<DocumentosArchivoDto>(
                        "SELECT * FROM GA_Files WHERE " + condicion, parameters).ToList();

                }
            }
            catch (Exception ex)
            {
                _ = ex.Message;
            }
            return resp;
        }

        /// <summary>
        /// Obtiene los documentos respaldados (GA_Files_Backup) de la empresa por llave 01, sin filtrar por las llaves 02 y 03.
        /// </summary>
        public ErrorDto<List<DocumentosArchivoDto>> Documentos_Backup_Obtener(int CodEmpresa, GaDocumento filtros)
        {
            var resp = new ErrorDto<List<DocumentosArchivoDto>> { Code = 0 };
            try
            {
                using var connection = new SqlConnection(_config.GetConnectionString(connectionStringName));
                resp.Result = connection.Query<DocumentosArchivoDto>(
                    "SELECT * FROM GA_Files_Backup WHERE EmpresaId = @empresa AND Llave_01 = @llave1",
                    new { empresa = CodEmpresa, llave1 = NormalizarTexto(filtros.llave1) }).ToList();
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
        /// Condición parametrizada por llaves; solo concatena texto fijo.
        /// </summary>
        private static (string Condicion, DynamicParameters Parametros) CondicionPorLlaves(GaDocumento filtros)
        {
            var llave2 = NormalizarFiltroOpcional(filtros.llave2);
            var llave3 = NormalizarFiltroOpcional(filtros.llave3);

            var condicion = "Llave_01 = @llave1";
            var parameters = new DynamicParameters();
            parameters.Add("@llave1", NormalizarTexto(filtros.llave1), DbType.String);

            if (llave2 != null)
            {
                condicion += " AND Llave_02 = @llave2";
                parameters.Add("@llave2", llave2, DbType.String);
            }

            if (llave3 != null)
            {
                // Incluye la llave exacta y sus consecutivos de carga múltiple (llave3-2, llave3-3...)
                condicion += @" AND (ISNULL(Llave_03, '') = @llave3
                                OR ISNULL(Llave_03, '') LIKE @llave3Consecutivo ESCAPE '\')";
                parameters.Add("@llave3", llave3, DbType.String);
                parameters.Add("@llave3Consecutivo", EscaparLike(llave3) + "-[0-9]%", DbType.String);
            }

            return (condicion, parameters);
        }

        private static void NormalizarDocumento(DocumentosArchivoDto data)
        {
            data.empresaid = NormalizarTexto(data.empresaid);
            data.moduloid = NormalizarTexto(data.moduloid);
            data.typeid = NormalizarTexto(data.typeid);
            data.llave_01 = NormalizarTexto(data.llave_01);
            data.llave_02 = NormalizarTexto(data.llave_02);
            data.llave_03 = NormalizarTexto(data.llave_03);
            data.filename = NormalizarTexto(data.filename);
            data.filetype = NormalizarTexto(data.filetype);
            data.registrousuario = NormalizarTexto(data.registrousuario);
            data.notas = NormalizarTexto(data.notas);
        }

        private static string NormalizarTexto(string? valor)
        {
            return valor?.Trim() ?? string.Empty;
        }

        private static string EscaparLike(string valor)
        {
            return valor.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace("[", "\\[");
        }

        private static string? NormalizarFiltroOpcional(string? valor)
        {
            // Llave vacía o nula = sin filtro (paridad VB6: se buscan documentos relacionados a la llave 1)
            return string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
        }

        /// <summary>
        /// Respalda y elimina únicamente el archivo seleccionado, validando empresa,
        /// módulo, tipo y llaves. El procedimiento devuelve 0 o -2.
        /// </summary>
        public ErrorDto Documentos_Eliminar(int CodEmpresa, GaDocumentoEliminarRequest request)
        {
            try
            {
                if (request is null || CodEmpresa <= 0 || request.fileid <= 0
                    || string.IsNullOrWhiteSpace(request.typeid)
                    || string.IsNullOrWhiteSpace(request.moduloid)
                    || string.IsNullOrWhiteSpace(request.llave01)
                    || string.IsNullOrWhiteSpace(request.usuario))
                    return new ErrorDto
                    {
                        Code = -1,
                        Description = "Debe seleccionar un documento válido para eliminar."
                    };

                using var connection = new SqlConnection(_config.GetConnectionString(connectionStringName));
                connection.Open();

                var codigo = connection.QuerySingle<int>(
                    "dbo.spGA_EliminarDocumentos",
                    new
                    {
                        Llave01 = NormalizarTexto(request.llave01),
                        Llave02 = NormalizarTexto(request.llave02),
                        Llave03 = NormalizarTexto(request.llave03),
                        Usuario = request.usuario.Trim(),
                        TypeId = request.typeid.Trim(),
                        EmpresaId = CodEmpresa,
                        ModuloId = request.moduloid.Trim(),
                        FileId = request.fileid
                    },
                    commandType: CommandType.StoredProcedure);

                var bitacoraRegistrada = codigo != 0 || RegistrarBitacora(connection, MovimientoElimina,
                    "Elimina Documento", request.fileid, request.usuario.Trim());

                return new ErrorDto
                {
                    Code = codigo,
                    Description = codigo == 0
                        ? ConAvisoBitacora("Documento eliminado correctamente.", bitacoraRegistrada)
                        : "El documento ya no existe o no coincide con la empresa, tipo o referencias seleccionadas. Actualice la lista."
                };
            }
            catch (Exception ex)
            {
                return new ErrorDto { Code = -1, Description = ex.Message };
            }
        }
    }
}
