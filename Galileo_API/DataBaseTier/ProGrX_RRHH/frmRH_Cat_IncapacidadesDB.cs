using Galileo.DataBaseTier;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX_RRHH;

namespace Galileo_API.DataBaseTier.ProGrX_RRHH;

public sealed class FrmRHCatIncapacidadesDB(IConfiguration config)
{
    private const string CodigoRequerido = "Debe indicar el código de la incapacidad.";
    private const string NoExiste = "La incapacidad ya no existe. Recargue el catálogo.";
    private static readonly RhCatalogoMensajes Mensajes = new(
        CodigoRequerido,
        NoExiste,
        "No se pudo guardar la incapacidad.",
        "Ya existe una incapacidad con el código indicado.",
        "Tipo de incapacidad guardado correctamente.",
        "No se pudo eliminar la incapacidad.",
        "Tipo de incapacidad eliminado correctamente.",
        "Tipo de Incapacidad: ");
    private readonly PortalDB _portalDb = new(config);
    private readonly RhCatalogoOperaciones _operaciones = new(config);

    public ErrorDto<List<RhCatIncapacidadData>> Obtener(int codEmpresa)
    {
        const string sql = """
            select rtrim(COD_INCAPACIDAD) as codigo,
                   rtrim(isnull(DESCRIPCION, '')) as descripcion,
                   cast(isnull(ACTIVA, 0) as bit) as activo,
                   cast(isnull(REQUIERE_AUTORIZACION, 0) as bit) as requiereAutorizacion,
                   isnull(PORC_PATRONO, 0) as porcPatrono,
                   rtrim(isnull(COD_CONCEPTO, '')) as codConcepto
            from dbo.RH_INCAPACIDADES_TIPOS
            order by COD_INCAPACIDAD
            """;

        return DbHelper.ExecuteListQuery<RhCatIncapacidadData>(_portalDb, codEmpresa, sql);
    }

    public ErrorDto<List<RhConceptoIncapacidad>> Conceptos(int codEmpresa)
    {
        const string sql = "select rtrim(COD_CONCEPTO) as codigo, rtrim(DESCRIPCION) as descripcion from RH_CONCEPTOS where SUMAR_EN = 'HRS_INCAPACIDAD' order by COD_CONCEPTO";
        return DbHelper.ExecuteListQuery<RhConceptoIncapacidad>(_portalDb, codEmpresa, sql);
    }

    public ErrorDto Guardar(int codEmpresa, string usuario, RhCatIncapacidadGuardarRequest request)
    {
        var esNueva = request.esNueva;
        var codigo = esNueva
            ? (request.codigo ?? string.Empty).Trim().ToUpperInvariant()
            : (request.codigo ?? string.Empty).TrimEnd();

        if (string.IsNullOrWhiteSpace(codigo))
            return DbHelper.ErrorResponse(CodigoRequerido);

        if ((esNueva || request.descripcion is not null) && string.IsNullOrWhiteSpace(request.descripcion))
            return DbHelper.ErrorResponse("Debe indicar la descripción de la incapacidad.");

        const string sql = """
            if @EsNueva = 1
            begin
                if exists (
                    select 1
                    from dbo.RH_INCAPACIDADES_TIPOS with (updlock, serializable)
                    where COD_INCAPACIDAD = @Codigo
                )
                    select 3
                else
                begin
                    insert into dbo.RH_INCAPACIDADES_TIPOS
                        (COD_INCAPACIDAD, DESCRIPCION, ACTIVA, REQUIERE_AUTORIZACION, PORC_PATRONO, COD_CONCEPTO, REGISTRO_USUARIO, REGISTRO_FECHA)
                    values (@Codigo, @Descripcion, @Activo, @RequiereAutorizacion, @PorcPatrono, @CodConcepto, @Usuario, dbo.Mygetdate())

                    select 2
                end
            end
            else
            begin
                update dbo.RH_INCAPACIDADES_TIPOS with (updlock, serializable)
                set DESCRIPCION = coalesce(@Descripcion, DESCRIPCION),
                    ACTIVA = @Activo, REQUIERE_AUTORIZACION = @RequiereAutorizacion, PORC_PATRONO = @PorcPatrono, COD_CONCEPTO = @CodConcepto
                where COD_INCAPACIDAD = @Codigo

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
            PorcPatrono = request.porcPatrono,
            CodConcepto = request.codConcepto,
            EsNueva = esNueva,
            Usuario = usuario
        }, Mensajes);
    }

    public ErrorDto Eliminar(int codEmpresa, string usuario, string codigo)
    {
        const string sql = """
            delete from dbo.RH_INCAPACIDADES_TIPOS where COD_INCAPACIDAD = @Codigo
            select @@rowcount
            """;

        return _operaciones.Eliminar(codEmpresa, usuario, codigo, sql, Mensajes);
    }
}
