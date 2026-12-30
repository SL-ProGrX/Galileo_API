using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using Galileo.BusinessLogic;
using Galileo.Models.ERROR;
using Galileo.Models.GA;

namespace Galileo.Controllers
{
    [Route("api/FrmGaDocumentos")]
    [Route("api/frmGA_Documentos")]
    [ApiController]
    [Authorize]
    public class FrmGaDocumentosController : ControllerBase
    {
        private readonly IConfiguration _config;
        readonly FrmGaDocumentosBl BL_GA_Documentos;


        public FrmGaDocumentosController(IConfiguration config)
        {
            _config = config;
            BL_GA_Documentos = new FrmGaDocumentosBl(_config);
        }


        [HttpGet("TiposDocumentos_Obtener")]
        public ErrorDto<List<TiposDocumentosArchivosDto>> TiposDocumentos_Obtener(int CodEmpresa, string Usuario, string Modulo)
        {
            return new FrmGaDocumentosBl(_config).TiposDocumentos_Obtener(CodEmpresa, Usuario, Modulo);
        }


        [HttpPost("Documentos_Insertar")]
        [ValidateAntiForgeryToken]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> Documentos_Insertar(
           [FromQuery] int CodEmpresa,
           [FromForm] DocumentoFormData formData)
        {

            var file = formData.File;
            var info = formData.Info;

            // Convertir el JSON a DTO
            var documentInfo = !string.IsNullOrEmpty(info)
                ? JsonConvert.DeserializeObject<DocumentosArchivoDto>(info) ?? new DocumentosArchivoDto()
                : new DocumentosArchivoDto();

            // Leer el archivo en un byte array
            byte[] fileContent = Array.Empty<byte>();
            if (file != null)
            {
                using (var memoryStream = new MemoryStream())
                {
                    await file.CopyToAsync(memoryStream);
                    fileContent = memoryStream.ToArray();
                }
            }

            documentInfo.filecontent = fileContent;
            // El código de empresa ya fue autorizado por EmpresaAccessFilter; no confiar en el valor del formulario.
            documentInfo.empresaid = CodEmpresa.ToString(System.Globalization.CultureInfo.InvariantCulture);

            var result = BL_GA_Documentos.Documentos_Insertar(CodEmpresa, documentInfo);

            return Ok(result);
        }


        [HttpPost("Documentos_Obtener")]
        [ValidateAntiForgeryToken]
        public List<DocumentosArchivoDto> Documentos_Obtener(GaDocumento filtros)
        {
            return new FrmGaDocumentosBl(_config).Documentos_Obtener(filtros);
        }


        [HttpPost("Documentos_Backup_Obtener")]
        [ValidateAntiForgeryToken]
        public ErrorDto<List<DocumentosArchivoDto>> Documentos_Backup_Obtener(
            [FromQuery] int CodEmpresa,
            [FromBody] GaDocumento filtros)
        {
            return BL_GA_Documentos.Documentos_Backup_Obtener(CodEmpresa, filtros);
        }


        [HttpPost("Documentos_RegistrarConsulta")]
        [ValidateAntiForgeryToken]
        public ErrorDto Documentos_RegistrarConsulta(
            [FromQuery] int CodEmpresa,
            [FromBody] GaDocumentoMovimientoRequest request)
        {
            return BL_GA_Documentos.Documentos_RegistrarConsulta(CodEmpresa, request);
        }


        [HttpGet("Documentos_Bitacora_Obtener")]
        public ErrorDto<List<GaDocumentoBitacoraDto>> Documentos_Bitacora_Obtener(
            [FromQuery] int CodEmpresa,
            [FromQuery] long fileId)
        {
            return BL_GA_Documentos.Documentos_Bitacora_Obtener(CodEmpresa, fileId);
        }


        [HttpPost("Documentos_Restaurar")]
        [ValidateAntiForgeryToken]
        public ErrorDto Documentos_Restaurar(
            [FromQuery] int CodEmpresa,
            [FromBody] GaDocumentoMovimientoRequest request)
        {
            return BL_GA_Documentos.Documentos_Restaurar(CodEmpresa, request);
        }


        [HttpGet("Almacenamiento_Obtener")]
        public ErrorDto<GaAlmacenamientoDto> Almacenamiento_Obtener([FromQuery] int CodEmpresa)
        {
            return BL_GA_Documentos.Almacenamiento_Obtener(CodEmpresa);
        }


        [HttpDelete("Documentos_Eliminar")]
        [ValidateAntiForgeryToken]
        public ErrorDto Documentos_Eliminar(
            [FromQuery] int? CodEmpresa,
            [FromQuery] int? CodCliente,
            [FromQuery] GaDocumentoEliminarRequest request)
        {
            var empresaId = CodEmpresa ?? CodCliente;
            if (!empresaId.HasValue || empresaId.Value <= 0)
                return new ErrorDto { Code = -1, Description = "CodEmpresa requerido." };

            return BL_GA_Documentos.Documentos_Eliminar(empresaId.Value, request);
        }
    }
}
