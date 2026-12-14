using Dapper;
using Galileo.Models.AF;
using Galileo.Models.ERROR;

namespace Galileo.DataBaseTier.ProGrX_Beneficios
{
    public partial class FrmAfBeneficiosIntegralPerDB
    {
        /// <summary>
        /// Guarda el teléfono del socio en dbo.Telefonos (misma lista de Registro de Personas):
        /// inserta (id_telefono 0) o actualiza.
        /// </summary>
        public ErrorDto Telefono_Guardar(int CodCliente, AfiBeneTelefonoGuardar telefono)
        {
            try
            {
                return telefono.id_telefono != 0
                    ? Telefono_Actualizar(CodCliente, telefono)
                    : Telefono_Agregar(CodCliente, telefono);
            }
            catch (Exception ex)
            {
                return new ErrorDto { Code = -1, Description = "Telefono_Guardar - " + ex.Message };
            }
        }

        private static object ParametrosTelefono(AfiBeneTelefonoGuardar telefono) => new
        {
            Cedula = (telefono.cedula ?? string.Empty).Trim(),
            TelefonoId = telefono.id_telefono,
            TipoId = telefono.tipo?.item,
            Numero = (telefono.telefono ?? string.Empty).Trim(),
            Ext = string.IsNullOrWhiteSpace(telefono.ext) ? null : telefono.ext.Trim(),
            Contacto = string.IsNullOrWhiteSpace(telefono.contacto) ? null : telefono.contacto.Trim(),
            Usuario = (telefono.user_registra ?? string.Empty).Trim(),
            IndPrincipal = 0
        };

        /// <summary>
        /// Inserta un nuevo teléfono y devuelve el id generado en Description.
        /// </summary>
        private ErrorDto Telefono_Agregar(int CodCliente, AfiBeneTelefonoGuardar telefono)
        {
            const string sqlInsert = FrmAFTelefonosDB.SqlValidarTelefono + @"
                INSERT INTO dbo.Telefonos (cedula, tipo, numero, ext, contacto, usuario, fecha, IND_PRINCIPAL)
                VALUES (@Cedula, @TipoId, @Numero, @Ext, @Contacto, @Usuario, dbo.MyGetDate(), @IndPrincipal);
                SELECT CAST(SCOPE_IDENTITY() AS int);";

            var result = DbHelper.WithConn(CreatePortalDb(), CodCliente, connection =>
                connection.QueryFirstOrDefault<int>(sqlInsert, ParametrosTelefono(telefono)));

            return new ErrorDto
            {
                Code = result.Code,
                Description = result.Code == 0 ? result.Result.ToString() : "Telefono_Agregar - " + result.Description
            };
        }

        /// <summary>
        /// Actualiza un teléfono existente (no modifica la marca de principal).
        /// </summary>
        private ErrorDto Telefono_Actualizar(int CodCliente, AfiBeneTelefonoGuardar telefono)
        {
            const string sqlUpdate = FrmAFTelefonosDB.SqlValidarTelefono + @"
                UPDATE dbo.Telefonos
                   SET numero = @Numero, ext = @Ext, contacto = @Contacto, tipo = @TipoId,
                       usuario = @Usuario, fecha = dbo.MyGetDate()
                 WHERE telefono = @TelefonoId AND cedula = @Cedula;";

            var result = DbHelper.WithConn(CreatePortalDb(), CodCliente, connection =>
                connection.Execute(sqlUpdate, ParametrosTelefono(telefono)));

            return new ErrorDto
            {
                Code = result.Code,
                Description = result.Code == 0
                    ? telefono.id_telefono.ToString()
                    : "Telefono_Actualizar - " + result.Description
            };
        }

        /// <summary>
        /// Obtiene los teléfonos del socio desde dbo.Telefonos (misma lista de Registro de Personas).
        /// </summary>
        public ErrorDto<List<AfiBeneTelefono>> Telefonos_Obtener(int CodCliente, string cedula)
        {
            const string sqlSelect = @"
                SELECT T.Telefono AS id, T.Telefono AS id_telefono, T.Cedula AS cedula,
                       ISNULL(T.Tipo, 0) AS tipo, ISNULL(T.Numero, '') AS telefono,
                       ISNULL(RTRIM(T.Ext), '') AS ext, ISNULL(T.Contacto, '') AS contacto,
                       ISNULL(T.Usuario, '') AS registro_usuario,
                       ISNULL(T.Fecha, GETDATE()) AS registro_fecha
                  FROM dbo.Telefonos T
                 WHERE T.Cedula = @cedula";

            var result = DbHelper.WithConn(CreatePortalDb(), CodCliente, connection =>
                connection.Query<AfiBeneTelefono>(sqlSelect, new { cedula = (cedula ?? string.Empty).Trim() }).ToList());

            return new ErrorDto<List<AfiBeneTelefono>>
            {
                Code = result.Code,
                Description = result.Code == 0 ? result.Description : "Telefonos_Obtener - " + result.Description,
                Result = result.Result ?? new List<AfiBeneTelefono>()
            };
        }

        /// <summary>
        /// Elimina un teléfono del socio por identificador.
        /// </summary>
        public ErrorDto Telefono_Eliminar(int CodCliente, int id, string usuario)
        {
            const string sql = "DELETE dbo.Telefonos WHERE telefono = @id";

            var result = DbHelper.WithConn(CreatePortalDb(), CodCliente, connection =>
                connection.Execute(sql, new { id }));

            return new ErrorDto
            {
                Code = result.Code,
                Description = result.Code == 0 ? result.Description : "Telefono_Eliminar" + result.Description
            };
        }
    }
}
