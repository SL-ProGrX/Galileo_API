using Galileo.Models.ERROR;
using Galileo_API.BusinessLogic.ProGrX_Procesos;
using Galileo_API.Models.ProGrX_Procesos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Galileo_API.Controllers.ProGrX_Procesos
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class FrmCcCaTarjetasVinculaController : ControllerBase
    {
        private readonly FrmCcCaTarjetasVinculaBL _bl;

        public FrmCcCaTarjetasVinculaController(IConfiguration config)
        {
            _bl = new FrmCcCaTarjetasVinculaBL(config);
        }

        [HttpGet("CC_CA_Tarjetas_Vincula_Inicializar")]
        public ErrorDto<CcCaTarjetasInicialData?> CC_CA_Tarjetas_Vincula_Inicializar(
            [FromQuery] int codEmpresa)
        {
            return _bl.CC_CA_Tarjetas_Vincula_Inicializar(codEmpresa);
        }

        [HttpGet("CC_CA_Tarjetas_Vincula_Tarjetas_Consultar")]
        public ErrorDto<List<CcCaTarjetasData>> CC_CA_Tarjetas_Vincula_Tarjetas_Consultar(
            [FromQuery] int codEmpresa,
            [FromQuery] CcCaTarjetasBuscarRequest request)
        {
            return _bl.CC_CA_Tarjetas_Vincula_Tarjetas_Consultar(codEmpresa, request);
        }

        [HttpPost("CC_CA_Tarjetas_Vincula_Operaciones_Consultar")]
        public ErrorDto<List<CcCaTarjetasOperacionData>> CC_CA_Tarjetas_Vincula_Operaciones_Consultar(
            [FromQuery] int codEmpresa,
            [FromBody] CcCaTarjetasOperacionesRequest request)
        {
            return _bl.CC_CA_Tarjetas_Vincula_Operaciones_Consultar(codEmpresa, request);
        }

        [HttpGet("CC_CA_Tarjetas_Vincula_Vencimientos_Consultar")]
        public ErrorDto<List<CcCaTarjetasVencimientoData>> CC_CA_Tarjetas_Vincula_Vencimientos_Consultar(
            [FromQuery] int codEmpresa,
            [FromQuery] CcCaTarjetasVencimientoRequest request)
        {
            return _bl.CC_CA_Tarjetas_Vincula_Vencimientos_Consultar(codEmpresa, request);
        }

        [HttpGet("CC_CA_Tarjetas_Vincula_Personas_Consultar")]
        public ErrorDto<List<CcCaTarjetasPersonaBusquedaData>> CC_CA_Tarjetas_Vincula_Personas_Consultar(
            [FromQuery] int codEmpresa,
            [FromQuery] string? filtro = null)
        {
            return _bl.CC_CA_Tarjetas_Vincula_Personas_Consultar(
                codEmpresa,
                filtro?.Trim() ?? string.Empty);
        }

        [HttpPost("CC_CA_Tarjetas_Vincula_Operacion_Vincular")]
        [ValidateAntiForgeryToken]
        public ActionResult<ErrorDto<CcCaTarjetasProcesoData>> CC_CA_Tarjetas_Vincula_Operacion_Vincular(
            [FromQuery] int codEmpresa,
            [FromBody] CcCaTarjetasOperacionRequest request)
        {
            var usuario = CC_CA_Tarjetas_Vincula_Usuario_Obtener();
            if (usuario is null)
                return Unauthorized();

            return _bl.CC_CA_Tarjetas_Vincula_Operacion_Vincular(
                codEmpresa, usuario, request);
        }

        // POST evita colocar el número completo de tarjeta en la URL.
        [HttpPost("CC_CA_Tarjetas_Vincula_Operacion_Desvincular")]
        [ValidateAntiForgeryToken]
        public ActionResult<ErrorDto<CcCaTarjetasProcesoData>> CC_CA_Tarjetas_Vincula_Operacion_Desvincular(
            [FromQuery] int codEmpresa,
            [FromBody] CcCaTarjetasOperacionRequest request)
        {
            var usuario = CC_CA_Tarjetas_Vincula_Usuario_Obtener();
            if (usuario is null)
                return Unauthorized();

            return _bl.CC_CA_Tarjetas_Vincula_Operacion_Desvincular(
                codEmpresa, usuario, request);
        }

        [HttpPost("CC_CA_Tarjetas_Vincula_Automatica_Ejecutar")]
        [ValidateAntiForgeryToken]
        public ActionResult<ErrorDto<CcCaTarjetasProcesoData>> CC_CA_Tarjetas_Vincula_Automatica_Ejecutar(
            [FromQuery] int codEmpresa)
        {
            var usuario = CC_CA_Tarjetas_Vincula_Usuario_Obtener();
            if (usuario is null)
                return Unauthorized();

            return _bl.CC_CA_Tarjetas_Vincula_Automatica_Ejecutar(
                codEmpresa, usuario);
        }

        [HttpPost("CC_CA_Tarjetas_Vincula_Notificaciones_Enviar")]
        [ValidateAntiForgeryToken]
        public ActionResult<ErrorDto<List<CcCaTarjetasNotificacionData>>> CC_CA_Tarjetas_Vincula_Notificaciones_Enviar(
            [FromQuery] int codEmpresa,
            [FromBody] CcCaTarjetasNotificarRequest request)
        {
            var usuario = CC_CA_Tarjetas_Vincula_Usuario_Obtener();
            if (usuario is null)
                return Unauthorized();

            return _bl.CC_CA_Tarjetas_Vincula_Notificaciones_Enviar(
                codEmpresa, usuario, request);
        }

        [HttpPost("CC_CA_Tarjetas_Vincula_Boleta_Obtener")]
        [ValidateAntiForgeryToken]
        public ActionResult<ErrorDto<string>> CC_CA_Tarjetas_Vincula_Boleta_Obtener(
            [FromQuery] int codEmpresa,
            [FromBody] CcCaTarjetasOperacionRequest request)
        {
            var usuario = CC_CA_Tarjetas_Vincula_Usuario_Obtener();
            if (usuario is null)
                return Unauthorized();

            return _bl.CC_CA_Tarjetas_Vincula_Boleta_Obtener(
                codEmpresa, usuario, request);
        }

        private string? CC_CA_Tarjetas_Vincula_Usuario_Obtener()
        {
            var usuario = User.FindFirst("UserName")?.Value
                ?? User.FindFirst(ClaimTypes.Name)?.Value;

            return string.IsNullOrWhiteSpace(usuario) || usuario.Length > 30
                ? null
                : usuario;
        }
    }
}