using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models.ERROR;
using Galileo.Models.Security;

namespace Galileo_API.DataBaseTier.ProGrX_RRHH;

internal sealed record RhCatalogoMensajes(
    string CodigoRequerido,
    string NoExiste,
    string ErrorGuardar,
    string Duplicado,
    string Guardado,
    string ErrorEliminar,
    string Eliminado,
    string DetalleBitacora);

internal sealed class RhCatalogoOperaciones(IConfiguration config)
{
    private const int ModuloRRHH = 23;
    private readonly PortalDB _portalDb = new(config);
    private readonly MSecurityMainDb _bitacora = new(config);

    public ErrorDto Guardar(int codEmpresa, string usuario, string codigo, string sql, object parametros, RhCatalogoMensajes mensajes)
    {
        var resultado = DbHelper.WithConn(_portalDb, codEmpresa, connection =>
        {
            connection.Open();
            using var transaction = connection.BeginTransaction();
            var accion = connection.QuerySingle<int>(sql, parametros, transaction);
            transaction.Commit();
            return accion;
        });

        if (resultado.Code < 0)
            return DbHelper.ErrorResponse(resultado.Description ?? mensajes.ErrorGuardar);
        if (resultado.Result == 0)
            return DbHelper.ErrorResponse(mensajes.NoExiste);
        if (resultado.Result == 3)
            return DbHelper.ErrorResponse(mensajes.Duplicado);

        var movimiento = resultado.Result == 2 ? "Registra - WEB" : "Modifica - WEB";
        return RegistrarBitacora(codEmpresa, usuario, movimiento, mensajes.DetalleBitacora + codigo, mensajes.Guardado);
    }

    public ErrorDto Eliminar(int codEmpresa, string usuario, string codigo, string sql, RhCatalogoMensajes mensajes)
    {
        codigo = (codigo ?? string.Empty).TrimEnd();
        if (string.IsNullOrWhiteSpace(codigo))
            return DbHelper.ErrorResponse(mensajes.CodigoRequerido);

        var resultado = DbHelper.ExecuteSingleQuery<int>(_portalDb, codEmpresa, sql, 0, new { Codigo = codigo });
        if (resultado.Code < 0)
            return DbHelper.ErrorResponse(resultado.Description ?? mensajes.ErrorEliminar);

        return resultado.Result == 0
            ? DbHelper.ErrorResponse(mensajes.NoExiste)
            : RegistrarBitacora(codEmpresa, usuario, "Elimina - WEB", mensajes.DetalleBitacora + codigo, mensajes.Eliminado);
    }

    private ErrorDto RegistrarBitacora(int empresa, string usuario, string movimiento, string detalle, string mensaje)
    {
        var resultado = _bitacora.Bitacora(new BitacoraInsertarDto
        {
            EmpresaId = empresa,
            Usuario = usuario,
            Modulo = ModuloRRHH,
            Movimiento = movimiento,
            DetalleMovimiento = detalle
        });

        return resultado.Code < 0
            ? new ErrorDto { Code = 1, Description = $"{mensaje} La bitácora no se pudo registrar. {resultado.Description}" }
            : DbHelper.OkResponse(mensaje);
    }
}
