namespace Galileo_API.Models.ProGrX_Nucleo
{
    public class SugefTipoCambioResult
    {
        public decimal? TC { get; set; }
    }

    public class SugefRomMonitorConsultaResult
    {
        public DateTime? Corte { get; set; }
        public string? NumerdoIdentificacion { get; set; }
        public string? PrimerApellidoCliente { get; set; }
        public string? SegundoApellidoCliente { get; set; }
        public string? NombreCliente { get; set; }
        public decimal? MontoMovimiento { get; set; }
        public decimal? SalarioPromedio { get; set; }
        public decimal? Monto_Col { get; set; }
        public decimal? Salario_Col { get; set; }
        public decimal? Monto_Dol { get; set; }
        public decimal? Salario_Dol { get; set; }
        public string? NombreClienteCompleto { get; set; }
        public string? Cedula { get; set; }
        public string? Tipo_Id_Desc { get; set; }
        public int? Id { get; set; }
        public string? Accion { get; set; }
        public int? Operaciones { get; set; }
        public DateTime? FechaNacimiento { get; set; }
        public string? Telefono { get; set; }
        public string? Email { get; set; }
        public DateTime? Verificado_Fecha { get; set; }
        public string? Verificado_Usuario { get; set; }
    }

    public class SugefRomMonitorDetalleResult
    {
        public string? TipoDoc { get; set; }
        public string? NumDoc { get; set; }
        public decimal? Monto_Col { get; set; }
        public decimal? Monto_Dol { get; set; }
        public string? Tipo_Doc_Desc { get; set; }
        public string? Concepto_Desc { get; set; }
        public DateTime? Registro_Fecha { get; set; }
        public string? Registro_Usuario { get; set; }
    }

    public class SugefRomMonitorFormaPagoResult
    {
        public DateTime Corte { get; set; }
        public string? Cod_Linea { get; set; }
        public string? Tipo_Documento { get; set; }
        public string? Cod_Transaccion { get; set; }
        public string? Cod_Forma_Pago { get; set; }
        public decimal? Monto_Col { get; set; }
        public decimal? Monto_Dol { get; set; }
        public string? Forma_Pago_Desc { get; set; }
        public string? Concepto_Desc { get; set; }
        public string? Origen_Recursos_Desc { get; set; }
        public string? Pagador_Desc { get; set; }
        public DateTime? Registra_Fecha { get; set; }
        public string? Registra_Usuario { get; set; }
        public DateTime? Or_Revisa_Fecha { get; set; }
        public string? Or_Revisa_Usuario { get; set; }
        public int? RomId { get; set; }
    }

    public class SugefRomMonitorFormaPagoLineaResult
    {
        public int Cod_Linea { get; set; }
        public string? Tipo_Documento { get; set; }
        public string? Cod_Transaccion { get; set; }
        public string? Cod_Entidad_Pago { get; set; }
        public string? Cod_Origen_Recursos { get; set; }
        public string? Pagador_Desc { get; set; }
        public string? Origen_Recursos_Desc { get; set; }
        public string? Notas { get; set; }
    }

    public class SugefRomMonitorVerificaParams
    {
        public int? RomId { get; set; }
        public string Usuario { get; set; } = string.Empty;
    }

    public class SugefRomMonitorVerificaResult
    {
        public int Pass { get; set; }
        public string? Mensaje { get; set; }
    }

    public class SugefRomMonitorParams
    {
        public DateTime? Corte { get; set; }
        public decimal? BaseDol { get; set; }
        public string Usuario { get; set; } = string.Empty;
    }

    public class SugefRomMonitorFormaPagoActualizaParams
    {
        public int? LineaId { get; set; }
        public string TipoDoc { get; set; } = string.Empty;
        public string NumDoc { get; set; } = string.Empty;
        public string PagadorId { get; set; } = string.Empty;
        public string Origen { get; set; } = string.Empty;
        public string Notas { get; set; } = string.Empty;
        public string Usuario { get; set; } = string.Empty;
    }
}
