namespace Galileo.Models.ProGrX.Clientes
{
    public class AfLiquidacionReportesData
    {
        public int mortalidad { get; set; }
        public decimal tneto { get; set; }
        public string? descripcion { get; set; }
    }

    public class AfLiqVersusRenunciaFiltros
    {
        public DateTime? FechaInicio { get; set; }
        public DateTime? FechaCorte { get; set; }
        public int? IdCausa { get; set; }
        public int? Institucion { get; set; }
        public string? Filtro { get; set; }
        public string? Desembolso { get; set; }
        public bool? ExcluirRevesadas { get; set; }
        public string? UnidadProgramatica { get; set; }
    }

    public class AfLiqVersusRenunciaCreditoData
    {
        public int? COD_RENUNCIA { get; set; }
        public int? LIQ { get; set; }
        public int? ID_CAUSA { get; set; }
        public string? CAUSA_RENUNCIAS { get; set; }
        public string? CEDULA { get; set; }
        public string? NOMBRE { get; set; }
        public DateTime? REGISTRO_FECHA { get; set; }
        public DateTime? FECLIQ { get; set; }
        public long? OPERACION { get; set; }
        public string? CODIGO { get; set; }
        public string? COD_DIVISA { get; set; }
        public string? DESCRIPCION { get; set; }
        public string? TIPO { get; set; }
        public string? Garantia { get; set; }
        public decimal? SALDO { get; set; }
        public decimal? MORA_INT_COR { get; set; }
        public decimal? INT_MORATORIO { get; set; }
        public decimal? INT_COR { get; set; }
        public decimal? INT_COR_TOTAL { get; set; }
        public decimal? INT_DEVOLUCION { get; set; }
        public decimal? CARGOS { get; set; }
        public decimal? MORA_PRINCIPAL { get; set; }
        public decimal? ABONO { get; set; }
        public decimal? APL_ABONO { get; set; }
        public decimal? APL_INT_COR { get; set; }
        public decimal? APL_INT_MORATORIO { get; set; }
        public decimal? APL_INT_DEVOLUCION { get; set; }
        public decimal? APL_PRINCIPAL { get; set; }
        public decimal? APL_CARGOS { get; set; }
        public decimal? APL_POLIZAS { get; set; }
        public decimal? APL_CARGOS_TOTAL { get; set; }
        public decimal? DIFERENCIA { get; set; }
        public string? REGISTRO_USER { get; set; }
    }

    public class AfLiqVersusRenunciaFondoData
    {
        public int? COD_RENUNCIA { get; set; }
        public int? LIQ { get; set; }
        public int? ID_CAUSA { get; set; }
        public string? CAUSA_RENUNCIAS { get; set; }
        public string? CEDULA { get; set; }
        public string? NOMBRE { get; set; }
        public DateTime? REGISTRO_FECHA { get; set; }
        public DateTime? FECLIQ { get; set; }
        public int? CONTRATO { get; set; }
        public string? COD_PLAN { get; set; }
        public string? DESCRIPCION { get; set; }
        public decimal? DISPONIBLE { get; set; }
        public int? LIQ_FND { get; set; }
        public decimal? REND_PENDIENTE { get; set; }
        public decimal? RENDIMIENTOS { get; set; }
        public decimal? APORTES { get; set; }
        public decimal? MULTA { get; set; }
        public decimal? ISR_MNT_GRAVABLE { get; set; }
        public decimal? ISR_MONTO { get; set; }
        public decimal? APL_DISPONIBLE { get; set; }
        public string? COD_DIVISA { get; set; }
        public decimal? DIFERENCIA { get; set; }
        public string? REGISTRO_USER { get; set; }
    }
}