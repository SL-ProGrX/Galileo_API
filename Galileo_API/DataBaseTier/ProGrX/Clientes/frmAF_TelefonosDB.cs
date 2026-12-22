using Dapper;
using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo.Models.ProGrX.Clientes;

namespace Galileo.DataBaseTier
{
    public class FrmAFTelefonosDB
    {
        private readonly IConfiguration _config;

        private const string SqlTiposTelefonos = @"
                    SELECT idTipoTelefono AS item,
                           nombreTipoTelefono AS descripcion
                    FROM dbo.AFI_TIPOS_TELEFONOS
                    WHERE Activo = 1
                    ORDER BY Prioridad;";

        private const string SqlTelefonosPorCedula = @"
                    SELECT T.Telefono,
                           T.Cedula,
                           T.Contacto,
                           T.Numero,
                           T.Tipo,
                           T.Ext,
                           T.Usuario,
                           T.Fecha,
                           T.IND_PRINCIPAL AS IndPrincipal
                    FROM dbo.Telefonos T
                    WHERE Cedula = @Cedula;";

        internal const string SqlValidarTelefono = @"
                    IF @IndPrincipal = 1
                       AND NOT EXISTS
                       (
                           SELECT 1
                           FROM dbo.AFI_TIPOS_TELEFONOS
                           WHERE idTipoTelefono = @TipoId
                             AND LOWER(LTRIM(RTRIM(nombreTipoTelefono))) = 'celular'
                       )
                    BEGIN
                        THROW 50001, 'El teléfono principal debe ser de tipo Celular.', 1;
                    END;

                    IF @Numero IS NULL OR LEN(@Numero) <> 8 OR @Numero LIKE '%[^0-9]%'
                    BEGIN
                        THROW 50001, 'El número de teléfono no es válido, debe tener 8 dígitos.', 1;
                    END;

                    IF LEFT(LTRIM(@Numero), 1) = '2'
                       AND EXISTS
                       (
                           SELECT 1
                           FROM dbo.AFI_TIPOS_TELEFONOS
                           WHERE idTipoTelefono = @TipoId
                             AND LOWER(LTRIM(RTRIM(nombreTipoTelefono))) = 'celular'
                       )
                    BEGIN
                        THROW 50001, 'Los teléfonos de tipo Celular no pueden iniciar con el número 2.', 1;
                    END;
                    ";

        /// <summary>
        /// Inserta un teléfono. Si se marca como principal, quita la marca a los demás de la misma cédula.
        /// </summary>
        private const string SqlTelefonoInsert = SqlValidarTelefono + @"
                    UPDATE dbo.Telefonos
                    SET IND_PRINCIPAL = 0
                    WHERE cedula = @Cedula
                      AND @IndPrincipal = 1;

                    INSERT INTO dbo.Telefonos
                    (
                        cedula,
                        tipo,
                        numero,
                        ext,
                        contacto,
                        usuario,
                        fecha,
                        IND_PRINCIPAL
                    )
                    VALUES
                    (
                        @Cedula,
                        @TipoId,
                        @Numero,
                        @Ext,
                        @Contacto,
                        @Usuario,
                        dbo.MyGetDate(),
                        @IndPrincipal
                    );";

        /// <summary>
        /// Actualiza un teléfono. Si se marca como principal, quita la marca a los demás de la misma cédula.
        /// </summary>
        private const string SqlTelefonoUpdate = SqlValidarTelefono + @"
                    UPDATE dbo.Telefonos
                    SET IND_PRINCIPAL = 0
                    WHERE cedula = (SELECT cedula FROM dbo.Telefonos WHERE telefono = @TelefonoId)
                      AND @IndPrincipal = 1;

                    UPDATE dbo.Telefonos
                    SET numero = @Numero,
                        ext = @Ext,
                        contacto = @Contacto,
                        tipo = @TipoId,
                        usuario = @Usuario,
                        fecha = dbo.MyGetDate(),
                        IND_PRINCIPAL = @IndPrincipal
                    WHERE telefono = @TelefonoId;";

        private const string SqlTelefonoDelete = @"
                    DELETE FROM dbo.Telefonos
                    WHERE telefono = @TelefonoId;";

        public FrmAFTelefonosDB(IConfiguration config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
        }
        
        /// <summary>
        /// Obtiene los tipos de teléfonos activos.
        /// </summary>
        /// <param name="CodEmpresa">Código de empresa.</param>
        /// <returns>Listado de tipos de teléfonos.</returns>
        public ErrorDto<List<DropDownListaGenericaModel>> AF_TiposTelefonos_Obtener(int CodEmpresa)
        {
            return DbHelper.ExecuteListQuery<DropDownListaGenericaModel>(
                CreatePortalDb(),
                CodEmpresa,
                SqlTiposTelefonos);
        }

        /// <summary>
        /// Obtiene los teléfonos asociados a una cédula.
        /// </summary>
        /// <param name="CodEmpresa">Código de empresa.</param>
        /// <param name="cedula">Cédula a consultar.</param>
        /// <returns>Listado de teléfonos asociados.</returns>
        public ErrorDto<List<AfTelefonosDto>> AF_Telefonos_ObtenerPorCedula(int CodEmpresa, string cedula)
        {
            return DbHelper.ExecuteListQuery<AfTelefonosDto>(
                CreatePortalDb(),
                CodEmpresa,
                SqlTelefonosPorCedula,
                new { Cedula = NormalizarTexto(cedula) });
        }


        /// <summary>
        /// Inserta un nuevo telefono.
        /// </summary>
        /// <param name="CodEmpresa"></param>
        /// <param name="request"></param>
        /// <returns></returns>
        public ErrorDto AF_Telefono_Insertar(int CodEmpresa, AfTelefonoGuardarRequest request)
        {
            if (request is null)
            {
                return DbHelper.ErrorResponse("Debe indicar los datos del teléfono.", -2);
            }

            var result = DbHelper.ExecuteNonQuery(
                CreatePortalDb(),
                CodEmpresa,
                SqlTelefonoInsert,
                CrearParametrosTelefono(request));

            return result.Code == 0
                ? DbHelper.OkResponse("Guardado correctamente")
                : DbHelper.ErrorResponse(
                    result.Description ?? "Error al insertar teléfono.",
                    result.Code.GetValueOrDefault(-1));
        }

        /// <summary>
        /// Actualiza un telefono existente.
        /// </summary>
        /// <param name="CodEmpresa"></param>
        /// <param name="request"></param>
        /// <returns></returns>
        public ErrorDto AF_Telefono_Actualizar(int CodEmpresa, AfTelefonoGuardarRequest request)
        {
            if (request is null)
            {
                return DbHelper.ErrorResponse("Debe indicar los datos del teléfono.", -2);
            }

            var result = DbHelper.ExecuteNonQuery(
                CreatePortalDb(),
                CodEmpresa,
                SqlTelefonoUpdate,
                CrearParametrosTelefonoActualizacion(request));

            return result.Code == 0
                ? DbHelper.OkResponse("Actualizado correctamente")
                : DbHelper.ErrorResponse(
                    result.Description ?? "Error al actualizar teléfono.",
                    result.Code.GetValueOrDefault(-1));
        }

        /// <summary>
        /// Elimina un teléfono.
        /// </summary>
        /// <param name="CodEmpresa">Código de empresa.</param>
        /// <param name="telefonoId">Identificador del teléfono.</param>
        /// <returns>Resultado de la operación.</returns>
        public ErrorDto AF_Telefono_Eliminar(int CodEmpresa, int telefonoId)
        {
            var result = DbHelper.ExecuteNonQuery(
                CreatePortalDb(),
                CodEmpresa,
                SqlTelefonoDelete,
                new { TelefonoId = telefonoId });

            return result.Code == 0
                ? DbHelper.OkResponse("Eliminado correctamente")
                : DbHelper.ErrorResponse(result.Description ?? "Error al eliminar teléfono.", result.Code.GetValueOrDefault(-1));
        }

        /// <summary>
        /// Crea parámetros seguros para insertar teléfonos.
        /// </summary>
        private static object CrearParametrosTelefono(AfTelefonoGuardarRequest request)
        {
            return new
            {
                Cedula = NormalizarTexto(request.cedula),
                TipoId = request.tipo,
                Numero = NormalizarTexto(request.numero),
                Ext = NormalizarOpcional(request.ext, "0"),
                Contacto = NormalizarOpcional(request.contacto, "N/A"),
                Usuario = NormalizarTexto(request.usuario),
                IndPrincipal = NormalizarIndPrincipal(request.indPrincipal)
            };
        }

        /// <summary>
        /// Crea parámetros seguros para actualizar teléfonos.
        /// </summary>
        private static object CrearParametrosTelefonoActualizacion(AfTelefonoGuardarRequest request)
        {
            return new
            {
                TelefonoId = request.telefono,
                TipoId = request.tipo,
                Numero = NormalizarTexto(request.numero),
                Ext = NormalizarOpcional(request.ext, "0"),
                Contacto = NormalizarOpcional(request.contacto, "N/A"),
                Usuario = NormalizarTexto(request.usuario),
                IndPrincipal = NormalizarIndPrincipal(request.indPrincipal)
            };
        }

        /// <summary>
        /// Normaliza el indicador de teléfono principal (smallint: 1 = principal, 0 = no).
        /// </summary>
        private static int NormalizarIndPrincipal(int valor) => valor == 1 ? 1 : 0;

        /// <summary>
        /// Normaliza un valor opcional usando un marcador inválido.
        /// </summary>
        private static string? NormalizarOpcional(string? valor, string marcadorInvalido)
        {
            var texto = NormalizarTexto(valor);
            if (string.Equals(texto, marcadorInvalido, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(texto))
            {
                return null;
            }

            return texto;
        }

        /// <summary>
        /// Crea una instancia de acceso al portal usando la configuración inyectada.
        /// </summary>
        private PortalDB CreatePortalDb() => new(_config);

        /// <summary>
        /// Normaliza valores de texto recibidos desde formularios.
        /// </summary>
        private static string NormalizarTexto(string? valor) => (valor ?? string.Empty).Trim();
    }
}
