using Galileo.Models.ERROR;
using Galileo_API.DataBaseTier.ProGrX_RRHH;
using Galileo_API.Models.ProGrX_RRHH;

namespace Galileo_API.BusinessLogic.ProGrX_RRHH;

public sealed class FrmRHCatIncapacidadesBL(IConfiguration config)
{
    private readonly FrmRHCatIncapacidadesDB _db = new(config);

    public ErrorDto<List<RhCatIncapacidadData>> Obtener(int codEmpresa)
        => _db.Obtener(codEmpresa);

    public ErrorDto<List<RhConceptoIncapacidad>> Conceptos(int codEmpresa) => _db.Conceptos(codEmpresa);

    public ErrorDto Guardar(int codEmpresa, string usuario, RhCatIncapacidadGuardarRequest request)
        => _db.Guardar(codEmpresa, usuario, request);

    public ErrorDto Eliminar(int codEmpresa, string usuario, string codigo)
        => _db.Eliminar(codEmpresa, usuario, codigo);
}
