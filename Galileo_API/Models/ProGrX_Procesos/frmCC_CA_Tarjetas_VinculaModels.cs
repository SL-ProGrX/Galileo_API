using System.ComponentModel.DataAnnotations;

namespace Galileo_API.Models.ProGrX_Procesos;

public class CcCaTarjetasPersonaData
{
    public string cedula { get; set; } = string.Empty;
    public string nombre { get; set; } = string.Empty;
}

public class CcCaTarjetasData : CcCaTarjetasPersonaData
{
    public string tarjeta_numero { get; set; } = string.Empty;
    public string tarjeta_mask { get; set; } = string.Empty;
    public string tarjeta_tipo { get; set; } = string.Empty;
    public string tarjeta_vence { get; set; } = string.Empty;
}

public sealed class CcCaTarjetasVencimientoData : CcCaTarjetasData
{
    public int ops { get; set; } = 0;
}

public sealed class CcCaTarjetasOperacionData : CcCaTarjetasPersonaData
{
    public int id_solicitud { get; set; } = 0;
    public string codigo { get; set; } = string.Empty;
    public string tarjeta_numero { get; set; } = string.Empty;
    public string tarjeta_mask { get; set; } = string.Empty;
    public string descripcion { get; set; } = string.Empty;
    public bool asignada { get; set; } = false;
}

public sealed class CcCaTarjetasBuscarRequest
{
    [StringLength(100)] public string cedula { get; set; } = string.Empty;
    [StringLength(100)] public string nombre { get; set; } = string.Empty;
    public bool activas { get; set; } = true;
}

public class CcCaTarjetasReferenciaRequest
{
    [Required, StringLength(20)] public string cedula { get; set; } = string.Empty;
    [Required, StringLength(30)] public string tarjeta_numero { get; set; } = string.Empty;
}

public sealed class CcCaTarjetasOperacionesRequest : CcCaTarjetasReferenciaRequest
{
    public bool activas { get; set; } = true;
}

public sealed class CcCaTarjetasOperacionRequest : CcCaTarjetasReferenciaRequest
{
    [Range(1, int.MaxValue)] public int id_solicitud { get; set; }
}

public sealed class CcCaTarjetasBoletaRequest : CcCaTarjetasReferenciaRequest
{
    [Range(0, int.MaxValue)] public int id_solicitud { get; set; }
}

public sealed class CcCaTarjetasVencimientoRequest
{
    [Required]
    public DateTime? inicio { get; set; }
    [Required]
    public DateTime? corte { get; set; }
    public bool activas { get; set; } = true;
}

public sealed class CcCaTarjetasNotificarRequest
{
    [Required, MinLength(1), MaxLength(500)]
    public List<CcCaTarjetasReferenciaRequest> casos { get; set; } = [];
}

public sealed class CcCaTarjetasNotificacionData : CcCaTarjetasReferenciaRequest
{
    public bool procesada { get; set; } = false;
    public string mensaje { get; set; } = string.Empty;
}

public sealed class CcCaTarjetasProcesoData
{
    public int pass { get; set; }
    public string mensaje { get; set; } = string.Empty;
    public string movimiento { get; set; } = string.Empty;
    public string advertencia { get; set; } = string.Empty;
}

public sealed class CcCaTarjetasInicialData
{
    public string inicio { get; set; } = string.Empty;
    public string corte { get; set; } = string.Empty;
}

public sealed class CcCaTarjetasPersonaBusquedaData : CcCaTarjetasPersonaData
{
    public string cedular { get; set; } = string.Empty;
}