namespace Galileo.Models.INV
{
    /// <summary>
    /// Fila de la plantilla de carga masiva. Los valores llegan como texto para validarlos en un solo lugar.
    /// </summary>
    public class ProductoCargaFilaDto
    {
        public int? Fila { get; set; }
        public string? Codigo { get; set; }
        public string? Descripcion { get; set; }
        public string? Linea { get; set; }
        public string? Sublinea { get; set; }
        public string? Marca { get; set; }
        public string? Unidad { get; set; }
        public string? Tipo { get; set; }
        public string? Codigo_Barras { get; set; }
        public string? Cabys { get; set; }
        public string? Costo { get; set; }
        public string? Precio { get; set; }
        public string? Impuesto_Ventas { get; set; }
        public string? Calcula_Inventario { get; set; }
        public string? Inventario_Minimo { get; set; }
        public string? Inventario_Maximo { get; set; }
        public string? Modelo { get; set; }
        public string? Observacion { get; set; }
    }

    public class ProductoCargaRequest
    {
        public string? Usuario { get; set; }
        public List<ProductoCargaFilaDto> Filas { get; set; } = new();
    }

    public class ProductoCargaResultadoDto
    {
        public int Fila { get; set; }
        public string Codigo { get; set; } = string.Empty;
        public string Descripcion { get; set; } = string.Empty;
        public bool Valido { get; set; }
        public string Mensaje { get; set; } = string.Empty;
    }

    public class ProductoCargaCatalogoDto
    {
        public string Codigo { get; set; } = string.Empty;
        public string Descripcion { get; set; } = string.Empty;
    }

    public class ProductoCargaSublineaDto
    {
        public string Linea { get; set; } = string.Empty;
        public string Linea_Descripcion { get; set; } = string.Empty;
        public string Sublinea { get; set; } = string.Empty;
        public string Sublinea_Descripcion { get; set; } = string.Empty;
        public string Cabys { get; set; } = string.Empty;
        public string Activo { get; set; } = string.Empty;
    }

    public class ProductoCargaCatalogosDto
    {
        public List<ProductoCargaSublineaDto> Sublineas { get; set; } = new();
        public List<ProductoCargaCatalogoDto> Marcas { get; set; } = new();
        public List<ProductoCargaCatalogoDto> Unidades { get; set; } = new();
    }
}
