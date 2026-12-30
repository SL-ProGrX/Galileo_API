using Galileo.DataBaseTier;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX_RRHH;

namespace Galileo_API.DataBaseTier.ProGrX_RRHH;

public sealed class FrmRHCatPermisosDB(IConfiguration config)
{
    private const string CodigoRequerido = "Debe indicar el código de el permiso.";
    private const string NoExiste = "El permiso ya no existe. Recargue el catálogo.";
    private static readonly RhCatalogoMensajes Mensajes = new(
        CodigoRequerido,
        NoExiste,
        "No se pudo guardar el permiso.",
        "Ya existe un permiso con el código indicado.",
        "Tipo de permiso laboral guardado correctamente.",
        "No se pudo eliminar el permiso.",
        "Tipo de permiso laboral eliminado correctamente.",
        "Tipo de Permiso Laboral: ");
    private readonly PortalDB _portalDb = new(config);
    private readonly RhCatalogoOperaciones _operaciones = new(config);

    public ErrorDto<List<RhCatPermisoData>> Obtener(int codEmpresa)
    {
        const string sql = """
            select rtrim(PERMISO_TIPO) as codigo,
                   rtrim(isnull(DESCRIPCION, '')) as descripcion,
                   cast(isnull(ACTIVO, 0) as bit) as activo,
                   cast(isnull(REQUIERE_AUTORIZACION, 0) as bit) as requiereAutorizacion,
                   PERMISO_HRS_MAX as horasMaximas,
                   cast(isnull(PERMISO_CGS, 0) as bit) as conGoceSalario
            from dbo.RH_PERMISOS_TIPOS
            order by PERMISO_TIPO
            """;

        return DbHelper.ExecuteListQuery<RhCatPermisoData>(_portalDb, codEmpresa, sql);
    }

    public ErrorDto Guardar(int codEmpresa, string usuario, RhCatPermisoGuardarRequest request)
    {
        var esNueva = request.esNueva;
        var codigo = esNueva
            ? (request.codigo ?? string.Empty).Trim()
            : (request.codigo ?? string.Empty).TrimEnd();

        if (string.IsNullOrWhiteSpace(codigo))
            return DbHelper.ErrorResponse(CodigoRequerido);

        if ((esNueva || request.descripcion is not null) && string.IsNullOrWhiteSpace(request.descripcion))
            return DbHelper.ErrorResponse("Debe indicar la descripción del permiso.");

        if (esNueva && request.horasMaximas is null)
            return DbHelper.ErrorResponse("Debe indicar las horas máximas del permiso.");

        const string sql = """
            if @EsNueva = 1
            begin
                if exists (
                    select 1
                    from dbo.RH_PERMISOS_TIPOS with (updlock, serializable)
                    where PERMISO_TIPO = @Codigo
                )
                    select 3
                else
                begin
                    insert into dbo.RH_PERMISOS_TIPOS
                        (PERMISO_TIPO, DESCRIPCION, ACTIVO, REQUIERE_AUTORIZACION, PERMISO_HRS_MAX, PERMISO_CGS, REGISTRO_USUARIO, REGISTRO_FECHA)
                    values (@Codigo, @Descripcion, @Activo, @RequiereAutorizacion, @HorasMaximas, @ConGoceSalario, @Usuario, dbo.Mygetdate())

                    select 2
                end
            end
            else
            begin
                update dbo.RH_PERMISOS_TIPOS with (updlock, serializable)
                set DESCRIPCION = coalesce(@Descripcion, DESCRIPCION),
                    ACTIVO = @Activo, REQUIERE_AUTORIZACION = @RequiereAutorizacion, PERMISO_HRS_MAX = coalesce(@HorasMaximas, PERMISO_HRS_MAX), PERMISO_CGS = @ConGoceSalario
                where PERMISO_TIPO = @Codigo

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
            RequiereAutorizacion = request.requiereAutorizacion,
            HorasMaximas = request.horasMaximas,
            ConGoceSalario = request.conGoceSalario,
            EsNueva = esNueva,
            Usuario = usuario
        }, Mensajes);
    }

    public ErrorDto Eliminar(int codEmpresa, string usuario, string codigo)
    {
        const string sql = """
            delete from dbo.RH_PERMISOS_TIPOS where PERMISO_TIPO = @Codigo
            select @@rowcount
            """;

        return _operaciones.Eliminar(codEmpresa, usuario, codigo, sql, Mensajes);
    }
}
