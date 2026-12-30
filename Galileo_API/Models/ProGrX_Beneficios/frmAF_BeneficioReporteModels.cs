namespace Galileo.Models.AF
{
    public class AfiBeneficiosData
    {
        public string item { get; set; } = string.Empty;
        public string descripcion { get; set; } = string.Empty;
    }

    public class AfiBeneDesastreBeneficioData : AfiBeneficiosData
    {
        public bool seleccionado { get; set; }
    }

    public class AfiBeneFormularioItemData
    {
        public int id_form { get; set; }
        public string descripcion { get; set; } = string.Empty;
    }

    /// <summary>Filtros del informe de desastres. Las fechas llegan como yyyy-MM-dd.</summary>
    public class AfiBeneDesastreFiltros
    {
        [System.Text.Json.Serialization.JsonRequired]
        public int codCliente { get; set; }
        public List<string> beneficios { get; set; } = new();
        public string? fechaInicio { get; set; }
        public string? fechaFin { get; set; }
        public string? cedula { get; set; }
        public string? nombre { get; set; }
        public string? expediente { get; set; }
        public string? estado { get; set; }
    }

    /// <summary>Filtros del Excel del cubo de desembolsos. Las fechas llegan como yyyy-MM-dd; vacías = todas.</summary>
    public class AfiBeneCuboFiltros
    {
        [System.Text.Json.Serialization.JsonRequired]
        public int codCliente { get; set; }
        public string? cod_beneficio { get; set; }
        public string? cedula { get; set; }
        public string? fechaInicio { get; set; }
        public string? fechaFin { get; set; }
    }

    public class AfiBeneDesastreReporteData
    {
        public int id_beneficio { get; set; }
        public string expediente { get; set; } = string.Empty;
        public string cedula { get; set; } = string.Empty;
        public string nombre { get; set; } = string.Empty;
        public DateTime? fecha_solicitud { get; set; }
        public DateTime? fecha_evento { get; set; }
        public string tipo_desastre { get; set; } = string.Empty;
        public string afectaciones { get; set; } = string.Empty;
        public string articulos { get; set; } = string.Empty;
        public string estado { get; set; } = string.Empty;
        public decimal? monto { get; set; }
    }

    /// <summary>Respuesta cruda de una pregunta del formulario de desastre.</summary>
    public class AfiBeneDesastreRespuestaData
    {
        public int id_beneficio { get; set; }
        public string pregunta { get; set; } = string.Empty;
        public int id_respuesta { get; set; }
        public int id_opciones { get; set; }
        public string? valor { get; set; }
        public string? opcion { get; set; }
    }
}
