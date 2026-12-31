using Microsoft.AspNetCore.Mvc;

namespace Galileo.Models.GA
{
    public class DocumentosArchivoDto
    {
        public string fileid { get; set; } = string.Empty;
        public string typeid { get; set; } = string.Empty;
        public string moduloid { get; set; } = string.Empty;
        public string llave_01 { get; set; } = string.Empty;
        public string llave_02 { get; set; } = string.Empty;
        public string llave_03 { get; set; } = string.Empty;
        public string filename { get; set; } = string.Empty;
        public string filetype { get; set; } = string.Empty;
        public byte[]? filecontent { get; set; }
        public string fechaemision { get; set; } = string.Empty;
        public string vencimiento { get; set; } = string.Empty;
        public string registrofecha { get; set; } = string.Empty;
        public string registrousuario { get; set; } = string.Empty;
        public string empresaid { get; set; } = string.Empty;
        public string enable { get; set; } = string.Empty;
        public string? notas { get; set; }
        /// <summary>Solo en respaldos: FileId que tenía en GA_Files.</summary>
        public long? fileidoriginal { get; set; }
    }

    public class GaDocumentoMovimientoRequest
    {
        public long? fileid { get; set; }
        public string usuario { get; set; } = string.Empty;
    }

    public class GaDocumentoBitacoraDto
    {
        public long logid { get; set; }
        public string movtypeid { get; set; } = string.Empty;
        public string detalle { get; set; } = string.Empty;
        public DateTime? registrofecha { get; set; }
        public string registrousuario { get; set; } = string.Empty;
    }

    public class GaAlmacenamientoDto
    {
        public string descripcion { get; set; } = string.Empty;
        public int cantidadarchivos { get; set; }
        public decimal? contrato_mb { get; set; }
        public decimal? tamano_mb { get; set; }
        public decimal? disponible_mb { get; set; }
        public DateTime? actualizado { get; set; }
        public DateTime? contratovence { get; set; }
    }

    public class TiposDocumentosArchivosDto
    {
        public string moduloid { get; set; } = string.Empty;
        public string typeid { get; set; } = string.Empty;
        public string descripcion { get; set; } = string.Empty;
        public string vencimientoapl { get; set; } = string.Empty;
    }

    public class GaDocumento
    {
        public string llave1 { get; set; } = string.Empty;
        public string? llave2 { get; set; }
        public string? llave3 { get; set; }
    }

    public class DocumentoFormData
    {
        [FromForm(Name = "file")]
        public IFormFile? File { get; set; }
        [FromForm(Name = "info")]
        public string? Info { get; set; }
    }

    public class GaDocumentoEliminarRequest
    {
        public long fileid { get; set; } = 0;
        public string typeid { get; set; } = string.Empty;
        public string moduloid { get; set; } = string.Empty;
        public string llave01 { get; set; } = string.Empty;
        public string? llave02 { get; set; }
        public string? llave03 { get; set; }
        public string usuario { get; set; } = string.Empty;
    }
}
