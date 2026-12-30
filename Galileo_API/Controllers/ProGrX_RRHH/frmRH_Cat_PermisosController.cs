using Galileo.Models.ERROR;
using Galileo_API.BusinessLogic.ProGrX_RRHH;
using Galileo_API.Extensions;
using Galileo_API.Filters;
using Galileo_API.Models.ProGrX_RRHH;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Galileo_API.Controllers.ProGrX_RRHH;

[Authorize]
[RequiereAccesoFormulario("frmRH_Cat_Permisos")]
[Route("api/[controller]")]
[ApiController]
public sealed class FrmRHCatPermisosController(IConfiguration config) : ControllerBase
{
    private readonly FrmRHCatPermisosBL _bl = new(config);

    [HttpGet("RH_CatPermisos_Obtener")]
    public ActionResult<ErrorDto<List<RhCatPermisoData>>> Obtener(int codEmpresa)
        => _bl.Obtener(codEmpresa);

    [HttpPost("RH_CatPermisos_Guardar")]
    [ValidateAntiForgeryToken]
    public ActionResult<ErrorDto> Guardar(int codEmpresa, RhCatPermisoGuardarRequest request)
    {
        var usuario = User.ObtenerUsuario();
        return _bl.Guardar(codEmpresa, usuario, request);
    }

    [HttpDelete("RH_CatPermisos_Eliminar")]
    [ValidateAntiForgeryToken]
    public ActionResult<ErrorDto> Eliminar(int codEmpresa, string codigo)
    {
        var usuario = User.ObtenerUsuario();
        return _bl.Eliminar(codEmpresa, usuario, codigo);
    }

}
