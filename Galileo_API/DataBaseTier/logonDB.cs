using Dapper;
using Microsoft.Data.SqlClient;
using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo.Models.Security;
using System.Data;
using System.Security.Cryptography;

namespace Galileo.DataBaseTier
{
    public class LogonDB
    {

        private readonly IConfiguration _config;
        private readonly ILogger? _logger;
        private readonly EnvioCorreoDB _envioCorreoDB;
        private readonly string sendEmail = "";
        private readonly string Notificaciones = "";
        private const string connectionStringName = "DefaultConnString";

        public LogonDB(IConfiguration config, ILogger? logger = null)
        {
            _config = config;
            _logger = logger;
            _envioCorreoDB = new EnvioCorreoDB(_config, logger);
            var enviaEmailValue = _config.GetSection("AppSettings").GetSection("EnviaEmail").Value;
            sendEmail = enviaEmailValue != null
                ? enviaEmailValue.ToString()
                : string.Empty;
            var notificacionesValue = _config.GetSection("AppSettings").GetSection("Notificaciones").Value;
            Notificaciones = notificacionesValue != null ? notificacionesValue.ToString() : string.Empty;
        }

        public IntentosObtenerDto? IntentosObtener()
        {
            using var connection = new SqlConnection(_config.GetConnectionString(connectionStringName));
            const string sql = "select KEY_INTENTOS,TIME_LOCK from US_PARAMETROS";
            return connection.QueryFirstOrDefault<IntentosObtenerDto>(sql);
        }

        public ErrorDto LoginObtener(LoginObtenerDto req)
        {
            ErrorDto resp = new ErrorDto();
            try
            {
                using var connection = new SqlConnection(_config.GetConnectionString(connectionStringName));
                int existe = connection.Query<int>("spSEG_Logon", req, commandType: CommandType.StoredProcedure).FirstOrDefault();

                if (existe == 0)
                {
                    resp.Code = 2;
                    resp.Description = "El Usuario o Contraseña no fueron encontrados, verifique...";
                }
                else if (existe == 1)
                {
                    resp.Code = 0;
                    resp.Description = "ok";
                }
            }
            catch (Exception ex)
            {
                resp.Code = 1;
                resp.Description =$"[LoginObtener] Usuario={req.Usuario} Error: {ex.Message}";
            }
            return resp;
        }

        public ErrorDto<List<ClientesEmpresasObtenerDto>> ClientesObtener(string usuario)
        {
            var response = new ErrorDto<List<ClientesEmpresasObtenerDto>>()
            {
                Result = new List<ClientesEmpresasObtenerDto>()
            };

            try
            {
                using (var connection = new SqlConnection(_config.GetConnectionString(connectionStringName)))
                {
                    var values = new
                    {
                        Usuario = usuario
                    };

                    response.Result = connection.Query<ClientesEmpresasObtenerDto>("spPGX_Usuario_Consultar_Clientes", values, commandType: CommandType.StoredProcedure)
                        .Where(empresa => string.Equals(empresa.usuario?.Trim(), usuario.Trim(), StringComparison.OrdinalIgnoreCase))
                        .ToList();
                }
            }
            catch (Exception ex)
            {
                response.Code = -1;
                response.Description = ex.Message;
            }

            return response;
        }

        public int ValidarDatos(string usuario, string email)
        {
            int Result = 0;

            string sql = "SELECT dbo.fxSEG_Token_Valida_Usuario( @usuario, @email, '' )";
            var values = new
            {
                usuario = usuario,
                email = email
            };

            try
            {
                using (var connection = new SqlConnection(_config.GetConnectionString(connectionStringName)))
                    Result = connection.Query<int>(sql, values).FirstOrDefault();
            }
            catch (Exception ex)
            {
                _ = ex.Message;
            }

            return Result;

        }

        public int ValidarToken(string usuario, string token)
        {
            int Result = 0;

            string sql = "SELECT dbo.fxSEG_Token_Valida( @usuario, @token )";
            var values = new
            {
                usuario = usuario,
                token = token
            };

            try
            {
                using (var connection = new SqlConnection(_config.GetConnectionString(connectionStringName)))
                    Result = connection.Query<int>(sql, values).FirstOrDefault();
            }
            catch (Exception ex)
            {
                _ = ex.Message;
            }

            return Result;

        }

        public int EnviarToken(string usuario, string token, string tokenKey)
        {
            int Result = 0;

            var values = new
            {
                Usuario = usuario,
                Token = token,
                TokenKey = tokenKey
            };

            try
            {
                using (var connection = new SqlConnection(_config.GetConnectionString(connectionStringName)))
                    Result = connection.Query<int>("spSEG_Token_Registra", values, commandType: CommandType.StoredProcedure).FirstOrDefault();
            }

            catch (Exception ex)
            {
                _ = ex.Message;
            }

            return Result;

        }

        public TfaData TFA_Data_Load(string usuario)
        {
            using var connection = new SqlConnection(_config.GetConnectionString(connectionStringName));
            return connection.QueryFirstOrDefault<TfaData?>(
                "[sp2FA_Usuario_Cfg]",
                new { Usuario = usuario },
                commandType: CommandType.StoredProcedure) ?? new TfaData();
        }

        public TfaData TFA_Efectivo_Load(string usuario)
        {
            using var connection = new SqlConnection(_config.GetConnectionString(connectionStringName));
            var politica = connection.QuerySingleOrDefault<ParametrosDto>(
                "SELECT TFA_IND, TFA_METODO FROM dbo.US_PARAMETROS")
                ?? throw new InvalidOperationException("No fue posible consultar la política general de 2FA.");
            return Galileo.BusinessLogic.Auth.MfaPolicy.ApplyGlobal(TFA_Data_Load(usuario), politica);
        }

        public async Task<ErrorDto> TFA_Codigo_EnviarMAIL(
            string usuario,
            string email,
            string nombreAplicacion)
        {
            var resp = new ErrorDto();

            if (sendEmail != "Y")
            {
                _logger?.LogError("El envio de correo 2FA esta deshabilitado en la configuracion efectiva.");
                resp.Code = -1;
                resp.Description = "El envío de correo para 2FA no está habilitado.";
                return resp;
            }

            try
            {
                var codigo2FA = Generate2FACode();
                await using (var connection = new SqlConnection(_config.GetConnectionString(connectionStringName)))
                {
                    resp.Code = (await connection.QueryAsync<int>(
                        "[sp2FA_Usuario_Codigo]",
                        new
                        {
                            Usuario = usuario,
                            Codigo = codigo2FA
                        },
                        commandType: CommandType.StoredProcedure)).FirstOrDefault();
                    resp.Description = "Ok";
                }

                var datos = new TfaDatosCorreo
                {
                    codigo = codigo2FA,
                    email = email
                };
                return await TfaCodigoEmail_Enviar(datos, nombreAplicacion);
            }
            catch (SqlException ex)
            {
                _logger?.LogError("No se pudo registrar el codigo 2FA. Error SQL: {SqlErrorNumber}", ex.Number);
                resp.Code = -1;
                resp.Description = ex.Message;
                return resp;
            }
            catch (Exception ex)
            {
                _logger?.LogError("Fallo el proceso de generacion del correo 2FA.");
                resp.Code = -1;
                resp.Description = ex.Message;
                return resp;
            }
        }

        public ErrorDto TFA_Codigo_Validar(string usuario, string codigo)
        {
            ErrorDto resp = new ErrorDto();

            try
            {
                using (var connection = new SqlConnection(_config.GetConnectionString(connectionStringName)))
                {

                    var procedure = "[sp2FA_Usuario_Codigo_Valida]";
                    var values = new
                    {
                        Usuario = usuario,
                        Codigo = codigo
                    };

                    resp.Code = connection.Query<int>(procedure, values, commandType: CommandType.StoredProcedure).FirstOrDefault();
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

        public static string Generate2FACode()
        {
            var code = RandomNumberGenerator.GetInt32(100000, 1000000);
            return code.ToString("D6");
        }

        public async Task<ErrorDto> TfaCodigoEmail_Enviar(
            TfaDatosCorreo datos,
            string nombreAplicacion,
            bool vinculacion = false)
        {
            var emailRequest = CrearCorreo2FA(datos, nombreAplicacion, vinculacion);
            return await _envioCorreoDB.QueueEmailAsync(Notificaciones, emailRequest);
        }

        private static EmailRequest CrearCorreo2FA(TfaDatosCorreo datos, string nombreAplicacion, bool vinculacion)
        {
            var sistema = System.Net.WebUtility.HtmlEncode(nombreAplicacion);
            var codigo = System.Net.WebUtility.HtmlEncode(datos.codigo);
            var asunto = $"{nombreAplicacion} | {(vinculacion ? "Vincular app" : "Inicio de sesión")}";
            var titulo = vinculacion ? "Vincular aplicación autenticadora" : "Código para iniciar sesión";
            var proceso = vinculacion ? "VINCULACIÓN DE APP" : "INICIO DE SESIÓN";
            var colorSistema = string.Equals(nombreAplicacion, "SSecurity", StringComparison.OrdinalIgnoreCase)
                ? "#8a4b09" : "#244d78";
            var descripcion = vinculacion
                ? $"Se solicitó vincular una aplicación autenticadora en {sistema}. Ingresa este código en la pantalla de vinculación:"
                : $"Se solicitó iniciar sesión en {sistema}. Ingresa este código en la pantalla de verificación:";
            var aviso = vinculacion
                ? "El código vence en cinco minutos. Si no solicitaste vincular una app, puedes ignorar este correo."
                : "Selecciona y copia el código. Al pegarlo en la aplicación, la verificación comienza automáticamente.";
            var advertencia = vinculacion
                ? "Por seguridad, no compartas este código con nadie."
                : "Por seguridad, no compartas este código con nadie. Si no solicitaste iniciar sesión, puedes ignorar este correo.";
            string body = $$$"""
                <!doctype html>
                <html lang="es">
                <head>
                    <meta charset="utf-8">
                    <meta name="viewport" content="width=device-width, initial-scale=1.0">
                    <meta http-equiv="X-UA-Compatible" content="IE=edge">
                    <meta name="color-scheme" content="light dark">
                    <meta name="supported-color-schemes" content="light dark">
                    <title>{{{sistema}}} · {{{titulo}}}</title>
                    <style>
                        @media (prefers-color-scheme: dark) {
                            .email-body { background-color:#111827 !important; color:#e5e7eb !important; }
                            .email-card, .email-header { background-color:#1f2937 !important; border-color:#374151 !important; }
                            .email-copy, .email-code-label { color:#cbd5e1 !important; }
                            .email-code-surface { background-color:#26364a !important; border-color:#40546d !important; }
                            .email-code { color:#ffffff !important; }
                            .email-footer { background-color:#17212f !important; border-color:#374151 !important; }
                        }
                    </style>
                </head>
                <body class="email-body" style="margin:0; padding:0; background-color:#f3f5f8; font-family:Arial, Helvetica, sans-serif; color:#243247;">
                    <div style="display:none; max-height:0; overflow:hidden; opacity:0; color:transparent;">
                        {{{sistema}}} · {{{titulo}}}. Ingresa el código en la pantalla correspondiente.
                    </div>
                    <table role="presentation" width="100%" border="0" cellspacing="0" cellpadding="0" style="width:100%; background-color:#f3f5f8;">
                        <tr>
                            <td align="center" style="padding:32px 12px;">
                                <table class="email-card" role="presentation" width="600" border="0" cellspacing="0" cellpadding="0" style="width:100%; max-width:600px; background-color:#ffffff; border:1px solid #dce3ec; border-radius:12px; overflow:hidden;">
                                    <tr>
                                        <td class="email-header" align="center" style="padding:28px 24px 22px; background-color:#ffffff;">
                                            <span class="email-copy" style="color:#243247; font-size:24px; font-weight:bold; letter-spacing:-0.5px;">ProGrX</span>
                                        </td>
                                    </tr>
                                    <tr>
                                        <td align="center" style="padding:18px 24px; background-color:{{{colorSistema}}};">
                                            <p style="margin:0 0 4px; color:#ffffff; font-size:20px; font-weight:bold;">{{{sistema}}}</p>
                                            <p style="margin:0; color:#ffffff; font-size:12px; font-weight:bold; letter-spacing:1px;">{{{proceso}}}</p>
                                        </td>
                                    </tr>
                                    <tr>
                                        <td style="padding:32px 36px 12px;">
                                            <h1 class="email-copy" style="margin:0 0 14px; color:#1f2937; font-size:23px; line-height:1.3; font-weight:700;">{{{titulo}}}</h1>
                                            <p class="email-copy" style="margin:0; color:#526174; font-size:15px; line-height:1.6;">{{{descripcion}}}</p>
                                        </td>
                                    </tr>
                                    <tr>
                                        <td align="center" style="padding:20px 36px 22px;">
                                            <table class="email-code-surface" role="presentation" border="0" cellspacing="0" cellpadding="0" style="width:100%; background-color:#f1f6fc; border:1px solid #d7e4f2; border-radius:8px;">
                                                <tr>
                                                    <td align="center" style="padding:18px 12px;">
                                                        <p class="email-code-label" style="margin:0 0 8px; color:#526174; font-size:12px; font-weight:bold; letter-spacing:1px; text-transform:uppercase;">Código de verificación</p>
                                                        <p class="email-code" style="margin:0; color:#173f6b; font-size:34px; line-height:1.2; font-weight:bold; letter-spacing:8px;">{{{codigo}}}</p>
                                                    </td>
                                                </tr>
                                            </table>
                                        </td>
                                    </tr>
                                    <tr>
                                        <td style="padding:0 36px 30px;">
                                            <p class="email-copy" style="margin:0 0 10px; color:#526174; font-size:13px; line-height:1.6;">{{{aviso}}}</p>
                                            <p class="email-copy" style="margin:0; color:#526174; font-size:13px; line-height:1.6;">{{{advertencia}}}</p>
                                        </td>
                                    </tr>
                                    <tr>
                                        <td class="email-footer" align="center" style="padding:18px 24px; background-color:#f7f8fa; border-top:1px solid #e5e9ef;">
                                            <span class="email-copy" style="color:#738096; font-size:12px; line-height:1.5;">System Logic · ProGrX &copy; {{{DateTime.Now.Year}}}</span>
                                        </td>
                                    </tr>
                                </table>
                            </td>
                        </tr>
                    </table>
                </body>
                </html>
                """;

            return new EmailRequest
            {
                To = datos.email,
                Subject = asunto,
                Body = body
            };

        }
    }
}
