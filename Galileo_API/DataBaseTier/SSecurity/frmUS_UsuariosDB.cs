using Dapper;
using Microsoft.Data.SqlClient;
using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo.Models.Security;
using System.Data;
using Galileo.BusinessLogic.Auth;

namespace Galileo.DataBaseTier
{
    public class FrmUsUsuariosDb
    {

        private readonly IConfiguration _config;
        private const string connectionStringName = "DefaultConnString";

        public FrmUsUsuariosDb(IConfiguration config)
        {
            _config = config;
        }

        public ErrorDto<ExplorerRootInfoDto> ExplorerRootInfoObtener(int codEmpresa)
        {
            try
            {
                var connectionString = new SqlConnectionStringBuilder(
                    _config.GetConnectionString(connectionStringName));
                return DbHelper.CreateOkResponse(new ExplorerRootInfoDto
                {
                    Servidor = connectionString.DataSource,
                    BaseDatos = connectionString.InitialCatalog,
                });
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse<ExplorerRootInfoDto>(ex.Message);
            }
        }

        /// <summary>
        /// Valida si existe el usuario en el sistema
        /// </summary>
        /// <param name="usuario"></param>
        /// <returns></returns>
        public ErrorDto<int> UsuarioExiste(string usuario)
        {
            var resp = DbHelper.CreateOkResponse(0);

            string sql = "select count(*) as 'Existe' from US_USUARIOS where Usuario = @usuario";
            var values = new
            {
                usuario = usuario,
            };

            try
            {
                using (var connection = new SqlConnection(_config.GetConnectionString(connectionStringName)))
                {
                    resp.Result = connection.Query<int>(sql, values).FirstOrDefault();
                }

            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse<int>(ex.Message);
            }

            return resp;
        }


        /// <summary>
        /// Guarda o Actualiza el usuario según el modo de edición
        /// </summary>
        /// <param name="usuarioDto"></param>
        /// <returns></returns>
        public ErrorDto<UsuarioModel> Usuario2FaActualizar(Usuario2FaRequest request, string actor)
        {
            try
            {
                using var connection = new SqlConnection(_config.GetConnectionString(connectionStringName));
                connection.Open();
                using var transaction = connection.BeginTransaction();
                var global = connection.QuerySingle<bool?>(
                    "SELECT ISNULL(TFA_IND, 0) FROM dbo.US_PARAMETROS WITH (UPDLOCK, HOLDLOCK)", transaction: transaction);
                if (global != false) throw new InvalidOperationException("El 2FA general está activo; no se puede modificar el del usuario.");
                var usuario = connection.QuerySingleOrDefault<UsuarioModel>("""
                    SELECT USUARIO AS UserName, UserID AS UserId, TFA_IND AS tfa_ind, TFA_METODO AS tfa_metodo
                    FROM dbo.US_USUARIOS WITH (UPDLOCK, HOLDLOCK) WHERE UserID = @UserId
                    """, new { request.UserId }, transaction)
                    ?? throw new InvalidOperationException("No se encontró el usuario.");
                var activo = request.TfaInd ?? usuario.tfa_ind ?? false;
                var metodo = request.TfaMetodo?.Trim().ToUpperInvariant() ?? usuario.tfa_metodo;
                if (activo && !MfaPolicy.EsMetodoValido(metodo))
                    throw new InvalidOperationException("Para activar el 2FA del usuario debe indicar el método MAIL o APP.");
                var actualizado = connection.QuerySingle<int>("""
                    DECLARE @Actualizados TABLE (Marca int NOT NULL);
                    UPDATE dbo.US_USUARIOS SET TFA_IND = @Activo, TFA_METODO = @Metodo
                    OUTPUT 1 INTO @Actualizados WHERE UserID = @UserId;
                    SELECT COUNT(*) FROM @Actualizados;
                    """, new { Activo = activo, Metodo = metodo, request.UserId }, transaction);
                if (actualizado != 1) throw new InvalidOperationException("No fue posible actualizar el 2FA del usuario.");
                if (usuario.tfa_ind != activo || !string.Equals(usuario.tfa_metodo, metodo, StringComparison.Ordinal))
                    connection.Execute("""
                        INSERT INTO dbo.US_Bitacora (Cod_Empresa, Usuario, Fecha_Hora, Modulo, Movimiento, Detalle, APP_NOMBRE)
                        VALUES (0, @Actor, GETDATE(), '13', 'MODIFICA - WEB', @Detalle, 'ProGrX_WEB')
                        """, new { Actor = actor, Detalle = $"2FA del usuario {usuario.UserName}: {(activo ? "activo" : "inactivo")}, método {metodo}" }, transaction);
                usuario.tfa_ind = activo;
                usuario.tfa_metodo = metodo;
                transaction.Commit();
                return DbHelper.CreateOkResponse(usuario);
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse<UsuarioModel>(ex.Message);
            }
        }

        public ErrorDto UsuarioGuardarActualizar(UsuarioModel usuarioDto, bool adminView, bool dirGlobal, bool adminPortal)
        {
            ErrorDto resp = new ErrorDto();
            try
            {
                using (var connection = new SqlConnection(_config.GetConnectionString(connectionStringName)))
                {
                    connection.Open();
                    using var transaction = connection.BeginTransaction();
                    var departamento = ValidarDepartamentoUsuario(connection, transaction, usuarioDto, adminView, dirGlobal);
                    var politicaGeneral = connection.QuerySingleOrDefault<bool?>(
                        "SELECT ISNULL(TFA_IND, 0) FROM dbo.US_PARAMETROS WITH (UPDLOCK, HOLDLOCK)",
                        transaction: transaction)
                        ?? throw new InvalidOperationException("No fue posible consultar la política general de 2FA.");
                    AplicarPolitica2Fa(connection, transaction, usuarioDto, adminPortal, politicaGeneral);
                    var procedure = "[spPGX_W_Usuario_Guardar_Actualizar]";

                    var parameters = new DynamicParameters();

                    parameters.Add("@Usuario", usuarioDto.UserName);
                    parameters.Add("@Identificacion", usuarioDto.Identificacion);
                    parameters.Add("@Nombre", usuarioDto.Nombre);
                    parameters.Add("@Notas", usuarioDto.Notas);
                    parameters.Add("@EMail", usuarioDto.Email);
                    parameters.Add("@TelCelular", usuarioDto.TelCelular);
                    parameters.Add("@TelTrabajo", usuarioDto.TelTrabajo);
                    parameters.Add("@ContabilizaCobranza", usuarioDto.ContabilizaCobranza);
                    parameters.Add("@UsuarioRegistro", usuarioDto.UsuarioRegistro);
                    parameters.Add("@UserId", usuarioDto.UserId, DbType.Int32, ParameterDirection.InputOutput);
                    parameters.Add("@ModoEdicion", (usuarioDto.ModoEdicion ?? false) ? 1 : 0);
                    parameters.Add("@EmpresaId", usuarioDto.EmpresaId);
                    parameters.Add("@NombreEmpresa", usuarioDto.NombreEmpresa);
                    parameters.Add("@AppVersion", usuarioDto.AppVersion);
                    parameters.Add("@AppName", "SSECURITY- WEB");
                    parameters.Add("@Maquina", usuarioDto.Maquina);
                    parameters.Add("@MACAdress", string.Empty);
                    parameters.Add("@Tfa_ind", (usuarioDto.tfa_ind ?? false) ? 1 : 0);
                    parameters.Add("@Tfa_metodo", usuarioDto.tfa_metodo);
                    parameters.Add("@EsAdminPortal", dbType: DbType.Boolean, direction: ParameterDirection.Output);


                    // Execute the stored procedure
                    connection.Execute(procedure, parameters, transaction, commandType: CommandType.StoredProcedure);

                    var userId = parameters.Get<int>("@UserId");
                    if (userId <= 0)
                        throw new InvalidOperationException("El procedimiento no devolvió un UserId válido para guardar el departamento.");

                    const string departmentSql = """
                        UPDATE dbo.US_USUARIOS
                        SET COD_DEPARTAMENTO = @Departamento
                        WHERE UserID = @UserId;
                        SELECT CASE WHEN EXISTS (
                            SELECT 1 FROM dbo.US_USUARIOS
                            WHERE UserID = @UserId AND COD_DEPARTAMENTO = @Departamento
                        ) THEN 1 ELSE 0 END;
                        """;
                    var departamentoGuardado = connection.QuerySingle<int>(departmentSql,
                        new { Departamento = departamento, UserId = userId }, transaction);
                    if (departamentoGuardado != 1)
                        throw new InvalidOperationException("No fue posible guardar el departamento del usuario.");

                    transaction.Commit();

                    // Retrieve the output values
                    var esAdminPortal = parameters.Get<bool>("@EsAdminPortal");


                    if (!esAdminPortal && !(usuarioDto.ModoEdicion ?? false) && usuarioDto.EmpresaId > 0)
                    {
                        try
                        {
                            SincronizaUsuarioCore(usuarioDto.EmpresaId, usuarioDto.UserName, usuarioDto.Nombre, "A", usuarioDto.UsuarioRegistro);
                        }
                        catch (Exception)
                        {
                            throw new InvalidOperationException("Se presento un problema al sincronizar el usuario con el Core");
                        }
                    }

                    resp.Description = "Ok";

                }
            }
            catch (SqlException ex)
            {
                resp.Code = -1;
                resp.Description = ex.Message;
            }
            catch (Exception ex)
            {
                resp.Code = -1;
                resp.Description = ex.Message;
            }
            return resp;
        }

        private static void AplicarPolitica2Fa(SqlConnection connection, SqlTransaction transaction,
            UsuarioModel usuario, bool adminPortal, bool politicaGeneral)
        {
            if (!MfaPolicy.CanEditIndividual(adminPortal, politicaGeneral) || usuario.tfa_ind is null)
            {
                if (usuario.ModoEdicion == true)
                {
                    var actual = connection.QuerySingle<UsuarioModel>(
                        "SELECT TFA_IND AS tfa_ind, TFA_METODO AS tfa_metodo FROM dbo.US_USUARIOS WHERE UserID = @UserId",
                        new { usuario.UserId }, transaction);
                    usuario.tfa_ind = actual.tfa_ind;
                    usuario.tfa_metodo = actual.tfa_metodo;
                }
                else
                {
                    usuario.tfa_ind = false;
                    usuario.tfa_metodo = "MAIL";
                }
            }
            else if (usuario.tfa_ind == true &&
                !string.Equals(usuario.tfa_metodo?.Trim(), "MAIL", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(usuario.tfa_metodo?.Trim(), "APP", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("El método de 2FA debe ser MAIL o APP.");
            }
        }

        private static string? ValidarDepartamentoUsuario(SqlConnection connection, SqlTransaction transaction,
            UsuarioModel usuario, bool adminView, bool dirGlobal)
        {
            UsuarioModel? existing = null;
            if (usuario.ModoEdicion == true)
            {
                const string userSql = """
                    SELECT UserID AS UserId, Usuario AS UserName, COD_DEPARTAMENTO AS CodDepartamento
                    FROM dbo.US_USUARIOS U WITH (UPDLOCK, HOLDLOCK)
                    WHERE UserID = @UserId AND Usuario = @UserName
                      AND (@AdminView = 1 OR ISNULL(KEY_ADMIN, 0) = 0)
                      AND (@DirGlobal = 1 OR EXISTS
                          (SELECT 1 FROM dbo.PGX_CLIENTES_USERS C WHERE C.USUARIO = U.USUARIO AND C.COD_EMPRESA = @EmpresaId));
                    """;
                existing = connection.QuerySingleOrDefault<UsuarioModel>(userSql,
                    new { usuario.UserId, usuario.UserName, usuario.EmpresaId, AdminView = adminView, DirGlobal = dirGlobal }, transaction);
                if (existing is null)
                    throw new InvalidOperationException("El usuario no existe o no tiene permisos para modificarlo.");
            }

            if (usuario.CodDepartamento is null && existing is not null)
                return existing.CodDepartamento;

            var codigo = usuario.CodDepartamento?.Trim() ?? "00";
            if (codigo.Length is 0 or > 10)
                throw new InvalidOperationException("Seleccione un departamento válido.");

            const string departmentSql = "SELECT ACTIVO FROM dbo.US_DEPARTAMENTOS WITH (UPDLOCK, HOLDLOCK) WHERE COD_DEPARTAMENTO = @Codigo;";
            var activo = connection.QuerySingleOrDefault<short?>(departmentSql, new { Codigo = codigo }, transaction);
            var isUnchanged = existing is not null && string.Equals(existing.CodDepartamento?.Trim(), codigo, StringComparison.OrdinalIgnoreCase);
            if (activo is null || (activo != 1 && !isUnchanged))
                throw new InvalidOperationException("El departamento no existe o está inactivo. Actualice el catálogo antes de guardar.");
            return codigo;
        }


        /// <summary>
        /// Consulta un usuario 
        /// </summary>
        /// <param name="paramUsuario"></param>
        /// <param name="codEmpresa"></param>
        /// <param name="AdminView"></param>
        /// <param name="DirGlobal"></param>
        /// <returns></returns>
        public ErrorDto<UsuarioModel?> UsuarioConsultar(string paramUsuario, int codEmpresa, bool AdminView, bool DirGlobal)
        {
            UsuarioModel? result = null;
            try
            {
                using (var connection = new SqlConnection(_config.GetConnectionString(connectionStringName)))
                {
                    var procedure = "[spPGX_W_Usuario_Consultar]";
                    var values = new
                    {
                        Usuario = paramUsuario,
                        Empresa = codEmpresa,
                        AdminView = AdminView,
                        DirGlobal = DirGlobal
                    };
                    result = connection.QueryFirstOrDefault<UsuarioModel>(procedure, values, commandType: CommandType.StoredProcedure);

                    if (result is not null)
                    {
                        const string departmentSql = "SELECT COD_DEPARTAMENTO FROM dbo.US_USUARIOS WHERE UserID = @UserId;";
                        result.CodDepartamento = connection.QuerySingleOrDefault<string>(departmentSql, new { result.UserId });
                    }

                    if (result != null && result.FechaIngreso != null)
                    {
                        DateTime? dFechaIngreso = result.FechaIngreso.Value.Date;
                        result.FechaIngreso = dFechaIngreso;
                    }

                    if (result != null && result.FechaUltimo != null)
                    {
                        DateTime? dFechaUltimo = result.FechaUltimo.Value.Date;
                        result.FechaUltimo = dFechaUltimo;
                    }
                }
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse<UsuarioModel?>(ex.Message);
            }
            return DbHelper.CreateOkResponse<UsuarioModel?>(result);
        }


        public ErrorDto<List<UsuarioModel>> UsuariosEmpresaObtener(int codEmpresa, bool AdminView, bool DirGlobal)
        {
            List<UsuarioModel>? result = null;
            try
            {
                using (var connection = new SqlConnection(_config.GetConnectionString(connectionStringName)))
                {
                    var procedure = "[spPGX_W_Usuarios_Empresa_Obtener]";
                    var values = new
                    {
                        Empresa = codEmpresa,
                        AdminView = AdminView,
                        DirGlobal = DirGlobal
                    };
                    result = connection.Query<UsuarioModel>(procedure, values, commandType: CommandType.StoredProcedure).ToList();
                    CompletarDepartamentosUsuarios(connection, result);
                }
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse<List<UsuarioModel>>(ex.Message);
            }
            return DbHelper.CreateOkResponse(result);
        }

        public ErrorDto<List<UsuarioModel>> UsuariosExplorerObtener(int codEmpresa)
        {
            List<UsuarioModel>? result = null;
            try
            {
                if (codEmpresa <= 0)
                    return DbHelper.CreateErrorResponse<List<UsuarioModel>>("La empresa es requerida.");

                using var connection = new SqlConnection(_config.GetConnectionString(connectionStringName));
                const string sql = """
                    SELECT
                        U.Usuario AS UserName,
                        U.UserID AS UserId,
                        U.Nombre AS Nombre,
                        CASE WHEN U.ESTADO = 'A' THEN 'Activo' ELSE 'Inactivo' END AS Estado,
                        U.Registro_Fecha AS FechaIngreso,
                        U.Fecha_Mod AS FechaUltimo,
                        U.Contabiliza AS ContabilizaCobranza,
                        U.COD_DEPARTAMENTO AS CodDepartamento
                    FROM US_USUARIOS U
                    INNER JOIN PGX_CLIENTES_USERS C ON C.USUARIO = U.USUARIO
                        AND C.COD_EMPRESA = @CodEmpresa
                    ORDER BY U.NOMBRE
                    """;
                result = connection.Query<UsuarioModel>(sql, new { CodEmpresa = codEmpresa }).ToList();
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse<List<UsuarioModel>>(ex.Message);
            }
            return DbHelper.CreateOkResponse(result);
        }

        private static void CompletarDepartamentosUsuarios(SqlConnection connection, List<UsuarioModel> usuarios)
        {
            const string sql = "SELECT UserID AS UserId, COD_DEPARTAMENTO AS CodDepartamento FROM dbo.US_USUARIOS WHERE UserID IN @UserIds;";
            var usuariosPorId = usuarios.ToLookup(usuario => usuario.UserId);
            foreach (var ids in usuariosPorId.Select(group => group.Key).Chunk(1000))
            {
                foreach (var item in connection.Query<UsuarioModel>(sql, new { UserIds = ids }))
                {
                    foreach (var usuario in usuariosPorId[item.UserId])
                        usuario.CodDepartamento = item.CodDepartamento;
                }
            }
        }

        public ErrorDto<List<UsuarioClienteDto>> UsuarioClientesConsultar(string nombreUsuario)
        {
            List<UsuarioClienteDto>? result = null;
            try
            {
                using (var connection = new SqlConnection(_config.GetConnectionString(connectionStringName)))
                {
                    var procedure = "[spPGX_Usuario_Consultar_Clientes]";
                    var values = new
                    {
                        Usuario = nombreUsuario
                    };
                    result = connection.Query<UsuarioClienteDto>(procedure, values, commandType: CommandType.StoredProcedure).ToList();
                }
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse<List<UsuarioClienteDto>>(ex.Message);
            }
            return DbHelper.CreateOkResponse(result);
        }

        public ErrorDto UsuarioClienteAsignar(UsuarioClienteAsignaDto usuarioClienteAsignaDto)
        {
            ErrorDto resp = new ErrorDto();
            try
            {
                string valEstado = usuarioClienteAsignaDto.Estado.Trim();
                string valNota = string.Empty;

                if (valEstado == "I")
                {
                    valNota = "Membresía al Rol: (" + usuarioClienteAsignaDto.CodigoEmpresa.ToString() + " ) " + usuarioClienteAsignaDto.NombreEmpresa;
                }
                else if (valEstado == "E")
                {
                    valNota = "Exclusión al Rol: ( " + usuarioClienteAsignaDto.CodigoEmpresa.ToString() + " ) " + usuarioClienteAsignaDto.NombreEmpresa;
                }

                using (SqlConnection connection = new SqlConnection(_config.GetConnectionString(connectionStringName)))
                {
                    try
                    {
                        int res;

                        var procedure = "[spPGX_Usuario_Cliente_Asigna]";
                        var values = new
                        {
                            Cliente = usuarioClienteAsignaDto.CodigoEmpresa,
                            Usuario = usuarioClienteAsignaDto.Usuario,
                            UsuarioRegistra = usuarioClienteAsignaDto.UsuarioRegistra,
                            TipoMov = usuarioClienteAsignaDto.Estado,
                            Notas = string.Empty
                        };

                        res = connection.Execute(procedure, values, /*transaction,*/ commandType: CommandType.StoredProcedure);

                        if (res > 0)
                        {
                            var procedureSegLog = "[spSEG_Log]";

                            var valuesSegLog = new
                            {
                                AppName = usuarioClienteAsignaDto.AppName,
                                AppVersion = usuarioClienteAsignaDto.AppVersion,
                                Usuario = usuarioClienteAsignaDto.Usuario,
                                Transac = "08",
                                Notas = valNota,
                                UserMov = usuarioClienteAsignaDto.UsuarioRegistra,
                                Equipo = usuarioClienteAsignaDto.Maquina,
                                EquipoMAC = string.Empty
                            };

                            res = connection.Execute(procedureSegLog, valuesSegLog, /*transaction,*/ commandType: CommandType.StoredProcedure);
                        }

                        if (res > 0)
                        {
                            if (usuarioClienteAsignaDto.Estado == "I")
                            {
                                res = SincronizaUsuarioCore(usuarioClienteAsignaDto.CodigoEmpresa ?? 0, usuarioClienteAsignaDto.Usuario, "", "A", usuarioClienteAsignaDto.UsuarioRegistra);
                            }
                            else
                            {
                                res = SincronizaUsuarioCore(usuarioClienteAsignaDto.CodigoEmpresa ?? 0, usuarioClienteAsignaDto.Usuario, "", "I", usuarioClienteAsignaDto.UsuarioRegistra);
                            }
                        }

                        if (res > 0)
                        {
                            resp.Code = 0;
                            resp.Description = string.Empty;
                        }
                        else
                        {
                            resp.Code = -1;
                        }

                    }
                    catch (Exception ex)
                    {
                        resp.Code = -1;
                        resp.Description = ex.Message;
                    }
                    return resp;
                }
            }
            catch (Exception ex)
            {
                resp.Code = -1;
                resp.Description = ex.Message;
            }
            return resp;
        }

        public ErrorDto<List<TipoTransaccionBitacora>> UsuarioCuentaTiposTransaccionObtener()
        {
            List<TipoTransaccionBitacora> resultado;
            try
            {
                using (var connection = new SqlConnection(_config.GetConnectionString(connectionStringName)))
                {
                    var query = $@"select cod_transac as 'Codigo' , rtrim(descripcion) as Descripcion from us_transacciones";
                    resultado = connection.Query<TipoTransaccionBitacora>(query).ToList();
                }
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse<List<TipoTransaccionBitacora>>(ex.Message);
            }
            return DbHelper.CreateOkResponse(resultado);
        }

        public ErrorDto<List<UsuarioCuentaBitacora>> UsuarioBitacoraConsultar(UsuarioBitacoraRequest request)
        {
            List<UsuarioCuentaBitacora>? result = null;
            try
            {
                using (var connection = new SqlConnection(_config.GetConnectionString(connectionStringName)))
                {
                    var procedure = "[spPGX_Usuario_Consultar_Bitacora]";
                    var values = new
                    {
                        Usuario = request.Usuario,
                        Lineas = request.Lineas,
                        FechaInicio = request.FechaInicio,
                        FechaCorte = request.FechaCorte,
                        CodTransac = request.CodTransac
                    };
                    result = connection.Query<UsuarioCuentaBitacora>(procedure, values, commandType: CommandType.StoredProcedure).ToList();
                }
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse<List<UsuarioCuentaBitacora>>(ex.Message);
            }
            return DbHelper.CreateOkResponse(result);
        }

        public ErrorDto<List<UsuarioClienteRolDto>> UsuarioClienteRolesConsultar(string nombreUsuario, string codEmpresa)
        {
            List<UsuarioClienteRolDto> result = new();
            try
            {
                using (var connection = new SqlConnection(_config.GetConnectionString(connectionStringName)))
                {
                    var procedure = "[spPGX_Usuario_Consultar_Roles]";
                    var values = new
                    {
                        Usuario = nombreUsuario,
                        CodEmpresa = codEmpresa
                    };
                    // El procedimiento devuelve CodRol como entero, mientras el
                    // contrato HTTP lo expone como texto para conservar el
                    // formato usado por SSecurity Web.
                    static object? Valor(IDataRecord row, string nombre)
                    {
                        var esperado = nombre.Replace("_", string.Empty, StringComparison.Ordinal)
                            .ToLowerInvariant();
                        for (var index = 0; index < row.FieldCount; index++)
                        {
                            var actual = row.GetName(index).Replace("_", string.Empty, StringComparison.Ordinal)
                                .ToLowerInvariant();
                            if (actual == esperado)
                                return row.IsDBNull(index) ? null : row.GetValue(index);
                        }
                        return null;
                    }

                    using var reader = connection.ExecuteReader(procedure, values, commandType: CommandType.StoredProcedure);
                    while (reader.Read())
                    {
                        result.Add(new UsuarioClienteRolDto
                        {
                            CodigoRol = Convert.ToString(Valor(reader, "CodigoRol")) ?? string.Empty,
                            Descripcion = Convert.ToString(Valor(reader, "Descripcion")) ?? string.Empty,
                            Asignado = Convert.ToBoolean(Valor(reader, "Asignado")),
                            RegistroFecha = Convert.ToDateTime(Valor(reader, "RegistroFecha")),
                            RegistroUsuario = Convert.ToString(Valor(reader, "RegistroUsuario")) ?? string.Empty
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse<List<UsuarioClienteRolDto>>(ex.Message);
            }
            return DbHelper.CreateOkResponse(result);
        }

        public ErrorDto<List<UsuarioClienteRolDto>> UsuarioClienteRolesExplorerObtener(string nombreUsuario, int codEmpresa)
        {
            try
            {
                const string sql = @"
                    SELECT
                        M.cod_Rol AS CodigoRol,
                        R.Descripcion,
                        CAST(1 AS bit) AS Asignado,
                        M.registro_Fecha AS RegistroFecha,
                        CAST('' AS nvarchar(100)) AS RegistroUsuario,
                        C.Nombre_Largo AS ClienteLink
                    FROM US_ROL_MIEMBROS M
                    INNER JOIN US_ROLES R ON R.cod_Rol = M.cod_Rol
                    INNER JOIN PGX_CLIENTES C ON C.cod_Empresa = M.cod_Empresa
                    WHERE M.Usuario = @NombreUsuario
                      AND (@CodEmpresa = 0 OR M.cod_Empresa = @CodEmpresa)
                    ORDER BY C.Nombre_Largo, R.Descripcion";

                using var connection = new SqlConnection(_config.GetConnectionString(connectionStringName));
                var result = connection.Query<UsuarioClienteRolDto>(sql, new { NombreUsuario = nombreUsuario, CodEmpresa = codEmpresa }).ToList();
                return DbHelper.CreateOkResponse(result);
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse<List<UsuarioClienteRolDto>>(ex.Message);
            }
        }

        public ErrorDto<List<RolMiembroExplorerDto>> RolMiembrosExplorerObtener(string rolId, int codEmpresa)
        {
            try
            {
                const string sql = @"
                    SELECT
                        U.Usuario,
                        U.Nombre,
                        M.registro_Fecha AS RegistroFecha,
                        CASE WHEN U.Estado = 'A' THEN 'Activo' ELSE 'Inactivo' END AS Estado,
                        C.Nombre_Largo AS ClienteLink
                    FROM US_ROL_MIEMBROS M
                    INNER JOIN US_USUARIOS U ON U.Usuario = M.Usuario
                    LEFT JOIN PGX_CLIENTES C ON C.cod_Empresa = M.cod_Empresa
                    WHERE M.cod_Rol = @RolId
                      AND (@CodEmpresa = 0 OR M.cod_Empresa = @CodEmpresa)
                    ORDER BY C.Nombre_Largo, U.Nombre, M.registro_Fecha";

                using var connection = new SqlConnection(_config.GetConnectionString(connectionStringName));
                var result = connection.Query<RolMiembroExplorerDto>(sql, new { RolId = rolId, CodEmpresa = codEmpresa }).ToList();
                return DbHelper.CreateOkResponse(result);
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse<List<RolMiembroExplorerDto>>(ex.Message);
            }
        }

        public ErrorDto UsuarioClienteRolAsignar(UsuarioClienteRolAsignaDto usuarioClienteRolAsignaDto)
        {
            ErrorDto resp = new ErrorDto();
            try
            {
                using (var connection = new SqlConnection(_config.GetConnectionString(connectionStringName)))
                {
                    var procedure = "[spPGX_Usuario_Rol_Asigna]";
                    var values = new
                    {
                        Cliente = usuarioClienteRolAsignaDto.CodigoEmpresa,
                        Usuario = usuarioClienteRolAsignaDto.Usuario,
                        Rol = usuarioClienteRolAsignaDto.CodigoRol,
                        UsuarioRegistra = usuarioClienteRolAsignaDto.UsuarioRegistra,
                        TipoMov = usuarioClienteRolAsignaDto.Estado
                    };
                    _ = connection.Execute(procedure, values, commandType: CommandType.StoredProcedure);
                    resp.Code = 0;
                    resp.Description = "OK";
                }
            }
            catch (Exception ex)
            {
                resp.Code = -1;
                resp.Description = ex.Message;
            }
            return resp;
        }

        public int SincronizaUsuarioCore(int pCodEmpresa, string pUsuario, string pNombre, string pEstado, string pUsrLogon)
        {
            int res = -1;

            var clienteConnString = new PortalDB(_config).ObtenerDbConnStringEmpresa(pCodEmpresa);
            try
            {
                using var connection = new SqlConnection(clienteConnString);
                var procedure = "[spSEG_SincronizaUsuarios]";

                var sincroUsuarioCore = new
                {
                    Usuario = pUsuario,
                    Nombre = pNombre,
                    Estado = pEstado,
                    RegUser = pUsrLogon
                };
                res = connection.Execute(procedure, sincroUsuarioCore, commandType: CommandType.StoredProcedure);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Se presento un problema al sincronizar el usuario con el Core: " + ex.Message);
            }
            return res;
        }

    }
}
