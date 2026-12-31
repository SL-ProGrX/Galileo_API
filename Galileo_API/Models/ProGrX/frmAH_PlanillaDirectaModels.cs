using System.Text.Json.Serialization;

namespace Galileo_API.Models.ProGrX
{
    public class FrmAhPlanillaDirectaCargadoDto
    {
        public string llave_01 { get; set; } = string.Empty;
        public string ref_01 { get; set; } = string.Empty;
        public decimal monto_01 { get; set; } = 0;
        public string detalle { get; set; } = string.Empty;
    }

    public class FrmAhPlanillaDirectaInconsistenciaDto
    {
        public string cedula { get; set; } = string.Empty;
        public string nombre { get; set; } = string.Empty;
        public decimal monto { get; set; } = 0;
        public string aplica { get; set; } = string.Empty;
        public string detalle { get; set; } = string.Empty;
    }

    public class FrmAhPlanillaDirectaCargaFilaRequest
    {
        public string llave_01 { get; set; } = string.Empty;
        public string ref_01 { get; set; } = string.Empty;
        public decimal monto_01 { get; set; } = 0;
    }

    public class FrmAhPlanillaDirectaCargadoRequest
    {
        public int cod_institucion { get; set; } = 0;
        public int proceso { get; set; } = 0;
        public string tipo_aporte { get; set; } = string.Empty;
        public string num_doc { get; set; } = string.Empty;
        public string archivo { get; set; } = string.Empty;
        public string registro_usuario { get; set; } = string.Empty;
        public List<FrmAhPlanillaDirectaCargaFilaRequest> registros { get; set; } = new();
    }

    public class FrmAhPlanillaDirectaProcesarRequest
    {
        public int cod_institucion { get; set; } = 0;
        public int proceso { get; set; } = 0;
        public string tipo_aporte { get; set; } = string.Empty;
        public string num_doc { get; set; } = string.Empty;
        public string registro_usuario { get; set; } = string.Empty;
        /// <summary>El usuario aceptó aplicar aunque ya existan planillas del mismo período y tipo.</summary>
        public bool? confirmar_coincidencias { get; set; }
    }

    public class FrmAhPlanillaDirectaBitacoraDto
    {
        public string documento { get; set; } = string.Empty;
        public string tipo_aporte { get; set; } = string.Empty;
        public int? casos { get; set; }
        public decimal? monto { get; set; }
        public DateTime? fecha_carga { get; set; }
        public string? usuario_carga { get; set; }
        public DateTime? fecha_aplica { get; set; }
        public string? usuario_aplica { get; set; }
        public string? notas { get; set; }
    }

    public class FrmAhPlanillaDirectaDuplicadosDto
    {
        public bool requiere_confirmacion { get; set; }
        public string mensaje { get; set; } = string.Empty;
        /// <summary>Documentos ya aplicados que se informan en el mensaje.</summary>
        [JsonIgnore]
        public List<string> documentos { get; set; } = new();
        /// <summary>Personas de la carga que ya tienen el mismo monto aplicado.</summary>
        public List<FrmAhPlanillaDirectaCoincidenciaDto> coincidencias { get; set; } = new();
    }

    public class FrmAhPlanillaDirectaCoincidenciaDto
    {
        public string cedula { get; set; } = string.Empty;
        public string documento { get; set; } = string.Empty;
    }

    /// <summary>Planilla ya aplicada que se compara contra la carga actual.</summary>
    public class FrmAhPlanillaDirectaAplicadaDto
    {
        public string documento { get; set; } = string.Empty;
        public string periodo { get; set; } = string.Empty;
        public bool mismo_monto { get; set; }
        public int personas { get; set; }
        public int coincidentes { get; set; }
    }

    public class FrmAhPlanillaDirectaProcesarResponse
    {
        public string accion { get; set; } = string.Empty;
        public string mensaje { get; set; } = string.Empty;
        public string num_doc { get; set; } = string.Empty;
        public string tipo_documento { get; set; } = string.Empty;
        public int total_registros { get; set; } = 0;
    }

    /// <summary>Resultado del SP spPAT_PlanillaDirecta_Procesa (columnas NumDoc y TipoDoc).</summary>
    public class FrmAhPlanillaDirectaProcesarSpDto
    {
        public string NumDoc { get; set; } = string.Empty;
        public string TipoDoc { get; set; } = string.Empty;
    }
}
