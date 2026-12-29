using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Galileo_API.Models.ProGrX_RRHH;

public sealed class RhCatProfesionData
{
    public string codigo { get; set; } = string.Empty;
    public string descripcion { get; set; } = string.Empty;
    public bool activo { get; set; }
}

public sealed class RhCatProfesionGuardarRequest
{
    public string codigo { get; set; } = string.Empty;
    public string? descripcion { get; set; }

    [JsonRequired]
    public bool activo { get; set; }

    [Required]
    public bool? esNueva { get; set; } = false;
}
