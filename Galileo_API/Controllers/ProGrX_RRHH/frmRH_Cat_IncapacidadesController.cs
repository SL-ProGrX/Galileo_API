using Galileo.Models.ERROR;
using Galileo_API.BusinessLogic.ProGrX_RRHH;
using Galileo_API.Extensions;
using Galileo_API.Filters;
using Galileo_API.Models.ProGrX_RRHH;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Galileo_API.Controllers.ProGrX_RRHH;

[Authorize]
[RequiereAccesoFormulario("frmRH_Cat_Incapacidades")]
[Route("api/[controller]")]
[ApiController]
public sealed class FrmRHCatIncapacidadesController(IConfiguration config) : ControllerBase
{
    private readonly FrmRHCatIncapacidadesBL _bl = new(config);

    [HttpGet("RH_CatIncapacidades_Obtener")]
    public ActionResult<ErrorDto<List<RhCatIncapacidadData>>> Obtener(int codEmpresa)
        => _bl.Obtener(codEmpresa);

    [HttpGet("RH_CatIncapacidades_Conceptos")]
    public ActionResult<ErrorDto<List<RhConceptoIncapacidad>>> Conceptos(int codEmpresa) => _bl.Conceptos(codEmpresa);

    [HttpPost("RH_CatIncapacidades_Guardar")]
    [ValidateAntiForgeryToken]
    public ActionResult<ErrorDto> Guardar(int codEmpresa, RhCatIncapacidadGuardarRequest request)
    {
        var usuario = User.ObtenerUsuario();
        return _bl.Guardar(codEmpresa, usuario, request);
    }

    [HttpDelete("RH_CatIncapacidades_Eliminar")]
    [ValidateAntiForgeryToken]
    public ActionResult<ErrorDto> Eliminar(int codEmpresa, string codigo)
    {
        var usuario = User.ObtenerUsuario();
        return _bl.Eliminar(codEmpresa, usuario, codigo);
    }

}
