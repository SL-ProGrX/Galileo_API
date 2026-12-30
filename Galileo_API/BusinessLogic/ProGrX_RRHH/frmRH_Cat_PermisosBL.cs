using Galileo.Models.ERROR;
using Galileo_API.DataBaseTier.ProGrX_RRHH;
using Galileo_API.Models.ProGrX_RRHH;

namespace Galileo_API.BusinessLogic.ProGrX_RRHH;

public sealed class FrmRHCatPermisosBL(IConfiguration config)
{
    private readonly FrmRHCatPermisosDB _db = new(config);

    public ErrorDto<List<RhCatPermisoData>> Obtener(int codEmpresa)
        => _db.Obtener(codEmpresa);


    public ErrorDto Guardar(int codEmpresa, string usuario, RhCatPermisoGuardarRequest request)
        => _db.Guardar(codEmpresa, usuario, request);

    public ErrorDto Eliminar(int codEmpresa, string usuario, string codigo)
        => _db.Eliminar(codEmpresa, usuario, codigo);
}
