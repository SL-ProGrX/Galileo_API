using System.Text.Json.Serialization;

namespace Galileo_API.Models.ProGrX_RRHH;

public sealed class RhCatPermisoData
{
    public string codigo { get; set; } = string.Empty;
    public string descripcion { get; set; } = string.Empty;
    public bool activo { get; set; }
    public bool requiereAutorizacion { get; set; }
    public int? horasMaximas { get; set; }
    public bool conGoceSalario { get; set; }
}

public sealed class RhCatPermisoGuardarRequest
{
    public string codigo { get; set; } = string.Empty;
    public string? descripcion { get; set; }

    [JsonRequired]
    public bool activo { get; set; }
    [JsonRequired]
    public bool requiereAutorizacion { get; set; }
    [JsonRequired]
    public int? horasMaximas { get; set; }
    [JsonRequired]
    public bool conGoceSalario { get; set; }

    [JsonRequired]
    public bool esNueva { get; set; }
}
