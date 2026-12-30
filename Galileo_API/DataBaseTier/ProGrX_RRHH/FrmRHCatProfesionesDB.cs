using Galileo.DataBaseTier;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX_RRHH;

namespace Galileo_API.DataBaseTier.ProGrX_RRHH;

public sealed class FrmRHCatProfesionesDB(IConfiguration config)
{
    private const string CodigoRequerido = "Debe indicar el código de la profesión.";
    private const string NoExiste = "La profesión ya no existe. Recargue el catálogo.";
    private static readonly RhCatalogoMensajes Mensajes = new(
        CodigoRequerido,
        NoExiste,
        "No se pudo guardar la profesión.",
        "Ya existe una profesión con el código indicado.",
        "Profesión guardada correctamente.",
        "No se pudo eliminar la profesión.",
        "Profesión eliminada correctamente.",
        "Catálogo de Profesión:  ");
    private readonly PortalDB _portalDb = new(config);
    private readonly RhCatalogoOperaciones _operaciones = new(config);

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

        return _operaciones.Guardar(codEmpresa, usuario, codigo, sql, new
        {
            Codigo = codigo,
            Descripcion = request.descripcion,
            Activo = request.activo,
            EsNueva = esNueva,
            Usuario = usuario
        }, Mensajes);
    }

    public ErrorDto Eliminar(int codEmpresa, string usuario, string codigo)
    {
        const string sql = """
            delete from dbo.RH_PROFESIONES where COD_PROFESION = @Codigo
            select @@rowcount
            """;

        return _operaciones.Eliminar(codEmpresa, usuario, codigo, sql, Mensajes);
    }
}
