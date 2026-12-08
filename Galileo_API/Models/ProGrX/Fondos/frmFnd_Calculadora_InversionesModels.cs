namespace Galileo.Models.ProGrX.Fondos
{
    public class FndCalculadoraPlanes
    {
        public string? Tipo_Deduc { get; set; }
        public decimal Porc_Deduc { get; set; }
        public int Tipo_Cdp { get; set; }
        public bool Pago_Cupones { get; set; }
        public DateTime? Web_Vence { get; set; }
        public bool Capitaliza_Rendimientos { get; set; }
        public decimal Tasa_Margen_Negociacion { get; set; }
        public int Base_Calculo { get; set; }
    }

    public class FndCalculadoraInversionesFlujoData
    {
        public int Secuencia { get; set; }
        public DateTime FechaVencimiento { get; set; }
        public int DiasReconocimiento { get; set; }
        public decimal Tasa { get; set; }
        public decimal BaseCalculo { get; set; }
        public decimal InteresesGanados { get; set; }
        public decimal AportacionExtra { get; set; }
        public decimal InteresGanadoAcumulado { get; set; }
        public decimal ISR { get; set; }
        public decimal TasaNeta { get; set; }
        public decimal InteresesGanadosNetos { get; set; }
        public decimal InteresGanadoAcumuladoNeto { get; set; }
        public decimal MontoInversionNeto { get; set; }
    }

    public class FiltrosCalculadora
    {
        public int pCalculoId { get; set; }
        public decimal txtInversion { get; set; }
        public decimal Plazo { get; set; }
        public decimal pTasa { get; set; }
        public decimal pTP_Sol { get; set; }
        public string? pFrecuenciaPago { get; set; }
        public decimal txtMonto { get; set; }
        public bool chkCapitaliza { get; set; }
        public string? Cedula { get; set; }
        public string? Plan { get; set; }
        public string? Usuario { get; set; }
    }

    /// <summary>
    /// Parámetros para consultar la tasa de referencia de inversión.
    /// </summary>
    public sealed class CalculadoraTasaRefParams
    {
        public required int PlazoDias { get; init; }
        public string Tipo { get; init; } = string.Empty;
        public string Plan { get; init; } = string.Empty;
        public required int Operadora { get; init; }
        public required bool ChkCupon { get; init; }
        public required int RpTipo { get; init; }
        public required int PlazoInv { get; init; }
        public int? CuponId { get; init; }
    }
}