using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo_API.BusinessLogic.ProGrX.Patrimonio;
using Galileo_API.Models.ProGrX;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Http.Features;
using System.Text.Json;

namespace Galileo_API.Controllers.ProGrX.Patrimonio
{
    [ApiController]
    [Route("api/[controller]")]
    public class FrmAhPlanillaDirectaController : ControllerBase
    {
        private readonly FrmAhPlanillaDirectaBL _bl;

        public FrmAhPlanillaDirectaController(IConfiguration config)
        {
            _bl = new FrmAhPlanillaDirectaBL(config);
        }

        [HttpGet("Ah_PlanillaDirecta_Instituciones_Obtener")]
        public ActionResult<ErrorDto<List<DropDownListaGenericaModel>>> Ah_PlanillaDirecta_Instituciones_Obtener(
            [FromQuery] int codEmpresa)
        {
            return _bl.Ah_PlanillaDirecta_Instituciones_Obtener(codEmpresa);
        }

        [HttpGet("Ah_PlanillaDirecta_Periodos_Obtener")]
        public ActionResult<ErrorDto<List<DropDownListaGenericaModel>>> Ah_PlanillaDirecta_Periodos_Obtener(
            [FromQuery] int codEmpresa)
        {
            return _bl.Ah_PlanillaDirecta_Periodos_Obtener(codEmpresa);
        }

        [HttpGet("Ah_PlanillaDirecta_Comprobante_Obtener")]
        public ActionResult<ErrorDto<string>> Ah_PlanillaDirecta_Comprobante_Obtener(
            [FromQuery] int codEmpresa,
            [FromQuery] int codInstitucion,
            [FromQuery] int proceso,
            [FromQuery] string tipoAporte)
        {
            return _bl.Ah_PlanillaDirecta_Comprobante_Obtener(
                codEmpresa,
                codInstitucion,
                proceso,
                tipoAporte);
        }

        [ValidateAntiForgeryToken]
        [HttpPost("Ah_PlanillaDirecta_Cargado")]
        public async Task<ActionResult<ErrorDto<List<FrmAhPlanillaDirectaCargadoDto>>>> Ah_PlanillaDirecta_Cargado(
            [FromQuery] int codEmpresa,
            [FromBody] FrmAhPlanillaDirectaCargadoRequest request)
        {
            return await _bl.Ah_PlanillaDirecta_Cargado(codEmpresa, request);
        }

        [ValidateAntiForgeryToken]
        [HttpPost("Ah_PlanillaDirecta_Cargado_Progreso")]
        public async Task Ah_PlanillaDirecta_Cargado_Progreso(
            [FromQuery] int codEmpresa,
            [FromBody] FrmAhPlanillaDirectaCargadoRequest request)
        {
            var cancellationToken = HttpContext.RequestAborted;
            Response.ContentType = "application/x-ndjson; charset=utf-8";
            Response.Headers.CacheControl = "no-store";
            HttpContext.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();

            async Task EscribirEventoAsync<T>(T evento)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                try
                {
                    var linea = JsonSerializer.Serialize(evento, OpcionesJsonProgreso);
                    await Response.WriteAsync(linea + "\n", cancellationToken);
                    await Response.Body.FlushAsync(cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    // El cliente cerró la conexión mientras se enviaba el evento.
                }
                catch (System.IO.IOException)
                {
                    // La respuesta ya no se puede entregar al cliente.
                }
            }

            var resultado = await _bl.Ah_PlanillaDirecta_Cargado(
                codEmpresa,
                request,
                procesadas => EscribirEventoAsync(new { procesadas }));

            await EscribirEventoAsync(new { resultado });
        }

        [HttpGet("Ah_PlanillaDirecta_Inconsistencias_Obtener")]
        public ActionResult<ErrorDto<List<FrmAhPlanillaDirectaInconsistenciaDto>>> Ah_PlanillaDirecta_Inconsistencias_Obtener(
            [FromQuery] int codEmpresa,
            [FromQuery] string numDoc)
        {
            return _bl.Ah_PlanillaDirecta_Inconsistencias_Obtener(codEmpresa, numDoc);
        }

        [HttpGet("Ah_PlanillaDirecta_Bitacora_Obtener")]
        public ActionResult<ErrorDto<List<FrmAhPlanillaDirectaBitacoraDto>>> Ah_PlanillaDirecta_Bitacora_Obtener(
            [FromQuery] int codEmpresa,
            [FromQuery, BindRequired] int proceso)
        {
            return _bl.Ah_PlanillaDirecta_Bitacora_Obtener(codEmpresa, proceso);
        }

        [ValidateAntiForgeryToken]
        [HttpPost("Ah_PlanillaDirecta_Duplicados_Validar")]
        public ActionResult<ErrorDto<FrmAhPlanillaDirectaDuplicadosDto>> Ah_PlanillaDirecta_Duplicados_Validar(
            [FromQuery] int codEmpresa,
            [FromBody] FrmAhPlanillaDirectaProcesarRequest request)
        {
            return _bl.Ah_PlanillaDirecta_Duplicados_Validar(codEmpresa, request);
        }

        [ValidateAntiForgeryToken]
        [HttpPost("Ah_PlanillaDirecta_Procesar")]
        public ActionResult<ErrorDto<FrmAhPlanillaDirectaProcesarResponse>> Ah_PlanillaDirecta_Procesar(
            [FromQuery] int codEmpresa,
            [FromBody] FrmAhPlanillaDirectaProcesarRequest request)
        {
            return _bl.Ah_PlanillaDirecta_Procesar(codEmpresa, request);
        }

        private static readonly JsonSerializerOptions OpcionesJsonProgreso =
            new(JsonSerializerDefaults.Web);
    }
}
