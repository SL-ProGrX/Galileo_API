using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models.ERROR;
using Galileo.Models.Security;

namespace Galileo_API.DataBaseTier.ProGrX_RRHH;

internal sealed class RhCatalogoOperaciones(IConfiguration config)
{
    private readonly PortalDB _portalDb = new(config);
    private readonly MSecurityMainDb _bitacora = new(config);

    public ErrorDto<int> Guardar(int codEmpresa, string sql, object parametros)
    {
        return DbHelper.WithConn(_portalDb, codEmpresa, connection =>
        {
            connection.Open();
            using var transaction = connection.BeginTransaction();
            var accion = connection.QuerySingle<int>(sql, parametros, transaction);
            transaction.Commit();
            return accion;
        });
    }

    public ErrorDto RegistrarBitacora(int empresa, string usuario, string movimiento, string detalle, string mensaje)
    {
        var resultado = _bitacora.Bitacora(new BitacoraInsertarDto
        {
            EmpresaId = empresa,
            Usuario = usuario,
            Modulo = 23,
            Movimiento = movimiento,
            DetalleMovimiento = detalle
        });

        return resultado.Code < 0
            ? new ErrorDto { Code = 1, Description = $"{mensaje} La bitácora no se pudo registrar. {resultado.Description}" }
            : DbHelper.OkResponse(mensaje);
    }
}
