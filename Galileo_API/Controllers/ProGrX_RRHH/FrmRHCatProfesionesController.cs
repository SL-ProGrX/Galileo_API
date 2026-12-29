using Galileo.Models.ERROR;
using Galileo_API.BusinessLogic.ProGrX_RRHH;
using Galileo_API.Extensions;
using Galileo_API.Filters;
using Galileo_API.Models.ProGrX_RRHH;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Galileo_API.Controllers.ProGrX_RRHH;

[Authorize]
[RequiereAccesoFormulario("frmRH_Cat_Profesiones")]
[Route("api/[controller]")]
[ApiController]
public sealed class FrmRHCatProfesionesController(IConfiguration config) : ControllerBase
{
    private readonly FrmRHCatProfesionesBL _bl = new(config);

    [HttpGet("RH_CatProfesiones_Obtener")]
    public ActionResult<ErrorDto<List<RhCatProfesionData>>> Obtener(int codEmpresa)
        => _bl.Obtener(codEmpresa);

    [HttpPost("RH_CatProfesiones_Guardar")]
    [ValidateAntiForgeryToken]
    public ActionResult<ErrorDto> Guardar(int codEmpresa, RhCatProfesionGuardarRequest request)
    {
        var usuario = User.ObtenerUsuario();
        return _bl.Guardar(codEmpresa, usuario, request);
    }

    [HttpDelete("RH_CatProfesiones_Eliminar")]
    [ValidateAntiForgeryToken]
    public ActionResult<ErrorDto> Eliminar(int codEmpresa, string codigo)
    {
        var usuario = User.ObtenerUsuario();
        return _bl.Eliminar(codEmpresa, usuario, codigo);
    }

}
