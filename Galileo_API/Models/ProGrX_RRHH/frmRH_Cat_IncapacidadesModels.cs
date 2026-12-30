using System.Text.Json.Serialization;

namespace Galileo_API.Models.ProGrX_RRHH;

public sealed class RhCatIncapacidadData
{
    public string codigo { get; set; } = string.Empty;
    public string descripcion { get; set; } = string.Empty;
    public bool activo { get; set; }
    public bool requiereAutorizacion { get; set; }
    public decimal porcPatrono { get; set; }
    public string codConcepto { get; set; } = string.Empty;
}

public sealed class RhCatIncapacidadGuardarRequest
{
    public string codigo { get; set; } = string.Empty;
    public string? descripcion { get; set; }

    [JsonRequired]
    public bool activo { get; set; }
    [JsonRequired]
    public bool requiereAutorizacion { get; set; }
    [JsonRequired]
    public decimal porcPatrono { get; set; }
    [JsonRequired]
    public string codConcepto { get; set; } = string.Empty;

    [JsonRequired]
    public bool esNueva { get; set; }
}

public sealed class RhConceptoIncapacidad
{
    public string codigo { get; set; } = string.Empty;
    public string descripcion { get; set; } = string.Empty;
}
