using System.Text.Json.Serialization;

namespace Galileo_API.Models.ProGrX_Pasivos
{
    public class CrApaReportesOperacion
    {
        public required string Operacion { get; set; }
        public string Acreedor { get; set; } = string.Empty;
        public decimal? Monto { get; set; }
        public decimal? Saldo { get; set; }
        public DateTime? Formaliza { get; set; }
    }

    public abstract class CrApaReportesOperacionCorte
    {
        public string Cod_Acreedor { get; set; } = string.Empty;
        public string Operacion { get; set; } = string.Empty;
        public decimal? Monto { get; set; }
        public decimal? Saldo_Hoy { get; set; }
        public DateTime? Fecha_Formaliza { get; set; }
        public decimal? Cuota { get; set; }
        public decimal? Tasa { get; set; }
        public int? Plazo { get; set; }
        public decimal? Saldo_Corte { get; set; }
        public DateTime? Corte { get; set; }
        public string Acreedor { get; set; } = string.Empty;
        public string Cuenta_Contable { get; set; } = string.Empty;
    }

    public class CrApaReportesSaldoCorte : CrApaReportesOperacionCorte
    {
        // JsonPropertyOrder mantiene las columnas heredadas primero en la exportación.
        [JsonPropertyOrder(1)]
        public int? N_Cuota { get; set; }
        [JsonPropertyOrder(1)]
        public int? Linea { get; set; }
        [JsonPropertyOrder(1)]
        public decimal? Abono { get; set; }
        [JsonPropertyOrder(1)]
        public decimal? Intereses { get; set; }
        [JsonPropertyOrder(1)]
        public decimal? Comision { get; set; }
        [JsonPropertyOrder(1)]
        public decimal? Amortizacion { get; set; }
        [JsonPropertyOrder(1)]
        public decimal? Cargos { get; set; }
        [JsonPropertyOrder(1)]
        public string Documento { get; set; } = string.Empty;
        [JsonPropertyOrder(1)]
        public DateTime? Fecha_Pago { get; set; }
    }

    public class CrApaReportesAuxiliarDetalle : CrApaReportesOperacionCorte
    {
        public string Cuenta_Descripcion { get; set; } = string.Empty;
        public string Linea_Codigo { get; set; } = string.Empty;
        public string Linea_Descripcion { get; set; } = string.Empty;
        public string Divisa { get; set; } = string.Empty;
        public string Divisa_Descripcion { get; set; } = string.Empty;
        public string Cod_Unidad { get; set; } = string.Empty;
        public string Unidad_Descripcion { get; set; } = string.Empty;
        public string Cod_Centro_Costo { get; set; } = string.Empty;
        public string Centro_Costo_Descripcion { get; set; } = string.Empty;
        public decimal? Disponible { get; set; }
    }

    public class CrApaReportesProyeccion
    {
        public long IdProyeccion { get; set; }
        public DateTime? FechaGeneracion { get; set; }
        public int? Cod_Acreedor { get; set; }
        public string Operacion { get; set; } = string.Empty;
        public int? NPeriodo { get; set; }
        public DateTime? FechaCorte { get; set; }
        public decimal? SaldoInicial { get; set; }
        public decimal? Interes { get; set; }
        public decimal? AbonoCapital { get; set; }
        public decimal? Cuota { get; set; }
        public decimal? SaldoFinal { get; set; }
        public decimal? Monto { get; set; }
        public decimal? Tasa { get; set; }
        public int? Plazo { get; set; }
        public string Acreedor { get; set; } = string.Empty;
        public string Cuenta_Contable { get; set; } = string.Empty;
        public string Cuenta_Descripcion { get; set; } = string.Empty;
        public string Linea_Codigo { get; set; } = string.Empty;
        public string Linea_Descripcion { get; set; } = string.Empty;
        public string Divisa { get; set; } = string.Empty;
        public string Divisa_Descripcion { get; set; } = string.Empty;
        public string Cod_Unidad { get; set; } = string.Empty;
        public string Unidad_Descripcion { get; set; } = string.Empty;
        public string Cod_Centro_Costo { get; set; } = string.Empty;
        public string Centro_Costo_Descripcion { get; set; } = string.Empty;
    }

    public class CrApaReportesResumenLinea
    {
        public string Cod_Acreedor { get; set; } = string.Empty;
        public string Descripcion { get; set; } = string.Empty;
        public int? Cod_Linea { get; set; }
        public string Codigo { get; set; } = string.Empty;
        public string Linea_Descripcion { get; set; } = string.Empty;
        public decimal? Monto { get; set; }
        public decimal? Saldo { get; set; }
        public decimal? Disponible { get; set; }
    }
}
