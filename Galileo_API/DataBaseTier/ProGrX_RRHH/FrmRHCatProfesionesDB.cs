using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models.ERROR;
using Galileo.Models.Security;
using Galileo_API.Models.ProGrX_RRHH;

namespace Galileo_API.DataBaseTier.ProGrX_RRHH;

public sealed class FrmRHCatProfesionesDB(IConfiguration config)
{
    private const int ModuloRRHH = 23;
    private const string CodigoRequerido = "Debe indicar el código de la profesión.";
    private const string NoExiste = "La profesión ya no existe. Recargue el catálogo.";
    private readonly PortalDB _portalDb = new(config);
    private readonly MSecurityMainDb _bitacora = new(config);

    public ErrorDto<List<RhCatProfesionData>> Obtener(int codEmpresa)
    {
        const string sql = """
            select rtrim(COD_PROFESION) as codigo,
                   rtrim(isnull(DESCRIPCION, '')) as descripcion,
                   cast(isnull(ACTIVO, 0) as bit) as activo
            from dbo.RH_PROFESIONES
            order by COD_PROFESION
            """;

        return DbHelper.ExecuteListQuery<RhCatProfesionData>(_portalDb, codEmpresa, sql);
    }

    public ErrorDto Guardar(int codEmpresa, string usuario, RhCatProfesionGuardarRequest request)
    {
        var esNueva = request.esNueva.GetValueOrDefault();
        var codigo = esNueva
            ? (request.codigo ?? string.Empty).Trim().ToUpperInvariant()
            : (request.codigo ?? string.Empty).TrimEnd();

        if (string.IsNullOrWhiteSpace(codigo))
            return DbHelper.ErrorResponse(CodigoRequerido);

        if (esNueva && request.descripcion is null)
            return DbHelper.ErrorResponse("Debe enviar la descripción de la profesión.");

        const string sql = """
            if @EsNueva = 1
            begin
                if exists (
                    select 1
                    from dbo.RH_PROFESIONES with (updlock, serializable)
                    where COD_PROFESION = @Codigo
                )
                    select 3
                else
                begin
                    insert into dbo.RH_PROFESIONES
                        (COD_PROFESION, DESCRIPCION, ACTIVO, REGISTRO_USUARIO, REGISTRO_FECHA)
                    values (@Codigo, @Descripcion, @Activo, @Usuario, dbo.Mygetdate())

                    select 2
                end
            end
            else
            begin
                update dbo.RH_PROFESIONES with (updlock, serializable)
                set DESCRIPCION = coalesce(@Descripcion, DESCRIPCION),
                    ACTIVO = @Activo
                where COD_PROFESION = @Codigo

                if @@rowcount > 0
                    select 1
                else
                    select 0
            end
            """;

        var result = DbHelper.WithConn(_portalDb, codEmpresa, connection =>
        {
            connection.Open();
            using var transaction = connection.BeginTransaction();
            var accion = connection.QuerySingle<int>(sql, new
            {
                Codigo = codigo,
                Descripcion = request.descripcion,
                Activo = request.activo,
                EsNueva = esNueva,
                Usuario = usuario
            }, transaction);
            transaction.Commit();
            return accion;
        });

        if (result.Code < 0)
            return DbHelper.ErrorResponse(result.Description ?? "No se pudo guardar la profesión.");

        if (result.Result == 0)
            return DbHelper.ErrorResponse(NoExiste);

        if (result.Result == 3)
            return DbHelper.ErrorResponse("Ya existe una profesión con el código indicado.");

        var movimiento = result.Result == 2 ? "Registra - WEB" : "Modifica - WEB";
        return RegistrarBitacora(codEmpresa, usuario, codigo, movimiento,
            "Profesión guardada correctamente.");
    }

    public ErrorDto Eliminar(int codEmpresa, string usuario, string codigo)
    {
        codigo = (codigo ?? string.Empty).TrimEnd();
        if (string.IsNullOrWhiteSpace(codigo))
            return DbHelper.ErrorResponse(CodigoRequerido);

        const string sql = """
            delete from dbo.RH_PROFESIONES where COD_PROFESION = @Codigo
            select @@rowcount
            """;

        var resultado = DbHelper.ExecuteSingleQuery<int>(_portalDb, codEmpresa, sql, 0, new { Codigo = codigo });
        if (resultado.Code < 0)
            return DbHelper.ErrorResponse(resultado.Description ?? "No se pudo eliminar la profesión.");

        return resultado.Result == 0
            ? DbHelper.ErrorResponse(NoExiste)
            : RegistrarBitacora(codEmpresa, usuario, codigo, "Elimina - WEB", "Profesión eliminada correctamente.");
    }

    private ErrorDto RegistrarBitacora(int codEmpresa, string usuario, string codigo, string movimiento, string mensaje)
    {
        var resultado = _bitacora.Bitacora(new BitacoraInsertarDto
        {
            EmpresaId = codEmpresa,
            Usuario = usuario,
            Modulo = ModuloRRHH,
            Movimiento = movimiento,
            DetalleMovimiento = $"Catálogo de Profesión:  {codigo}"
        });

        return resultado.Code < 0
            ? new ErrorDto { Code = 1, Description = $"{mensaje} La bitácora no se pudo registrar. {resultado.Description}" }
            : DbHelper.OkResponse(mensaje);
    }
}
