using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models.ERROR;
using Galileo.Models.Security;
using Galileo_API.Models.ProGrX_RRHH;

namespace Galileo_API.DataBaseTier.ProGrX_RRHH;

public sealed class FrmRHCatIncapacidadesDB(IConfiguration config)
{
    private const int ModuloRRHH = 23;
    private const string CodigoRequerido = "Debe indicar el código de la incapacidad.";
    private const string NoExiste = "La incapacidad ya no existe. Recargue el catálogo.";
    private readonly PortalDB _portalDb = new(config);
    private readonly MSecurityMainDb _bitacora = new(config);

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

        if (esNueva && request.descripcion is null)
            return DbHelper.ErrorResponse("Debe enviar la descripción de la incapacidad.");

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

        var result = DbHelper.WithConn(_portalDb, codEmpresa, connection =>
        {
            connection.Open();
            using var transaction = connection.BeginTransaction();
            var accion = connection.QuerySingle<int>(sql, new
            {
                Codigo = codigo,
                Descripcion = request.descripcion,
                Activo = request.activo,
                RequiereAutorizacion = request.requiereAutorizacion,
                PorcPatrono = request.porcPatrono,
                CodConcepto = request.codConcepto,
                EsNueva = esNueva,
                Usuario = usuario
            }, transaction);
            transaction.Commit();
            return accion;
        });

        if (result.Code < 0)
            return DbHelper.ErrorResponse(result.Description ?? "No se pudo guardar la incapacidad.");

        if (result.Result == 0)
            return DbHelper.ErrorResponse(NoExiste);

        if (result.Result == 3)
            return DbHelper.ErrorResponse("Ya existe una incapacidad con el código indicado.");

        var movimiento = result.Result == 2 ? "Registra - WEB" : "Modifica - WEB";
        return RegistrarBitacora(codEmpresa, usuario, codigo, movimiento,
            "Tipo de incapacidad guardado correctamente.");
    }

    public ErrorDto Eliminar(int codEmpresa, string usuario, string codigo)
    {
        codigo = (codigo ?? string.Empty).TrimEnd();
        if (string.IsNullOrWhiteSpace(codigo))
            return DbHelper.ErrorResponse(CodigoRequerido);

        const string sql = """
            delete from dbo.RH_INCAPACIDADES_TIPOS where COD_INCAPACIDAD = @Codigo
            select @@rowcount
            """;

        var resultado = DbHelper.ExecuteSingleQuery<int>(_portalDb, codEmpresa, sql, 0, new { Codigo = codigo });
        if (resultado.Code < 0)
            return DbHelper.ErrorResponse(resultado.Description ?? "No se pudo eliminar la incapacidad.");

        return resultado.Result == 0
            ? DbHelper.ErrorResponse(NoExiste)
            : RegistrarBitacora(codEmpresa, usuario, codigo, "Elimina - WEB", "Tipo de incapacidad eliminado correctamente.");
    }

    private ErrorDto RegistrarBitacora(int codEmpresa, string usuario, string codigo, string movimiento, string mensaje)
    {
        var resultado = _bitacora.Bitacora(new BitacoraInsertarDto
        {
            EmpresaId = codEmpresa,
            Usuario = usuario,
            Modulo = ModuloRRHH,
            Movimiento = movimiento,
            DetalleMovimiento = $"Tipo de Incapacidad: {codigo}"
        });

        return resultado.Code < 0
            ? new ErrorDto { Code = 1, Description = $"{mensaje} La bitácora no se pudo registrar. {resultado.Description}" }
            : DbHelper.OkResponse(mensaje);
    }
}
