using System.Text.Json.Serialization;

namespace Galileo_API.Models.ProGrX.Cajas
{
    public class CajasSocioResult
    {
        public string? Cedula { get; set; } = string.Empty;
        public string? CedulaR { get; set; } = string.Empty;
        public string? Nombre { get; set; } = string.Empty;
    }

    public class CajasServicioConsultaParams
    {
        public string? CodCaja { get; set; }
        public string? ServicioBusqueda { get; set; }
    }

    public class CajasServicioResult
    {
        public string? Cod_Servicio { get; set; } = string.Empty;
        public string? ServicioDesc { get; set; } = string.Empty;
        [JsonPropertyName("Genera_Factura")]
        public int Genera_Factura { get; set; }
        [JsonPropertyName("Cabys")]
        public string? Cabys { get; set; } = string.Empty;
        public string? Cod_Recaudador { get; set; } = string.Empty;
        public string? RecaudadorDesc { get; set; } = string.Empty;
    }

    public class CajasTransacValidacionResult
    {
        public string? Advertencias { get; set; } = string.Empty;
        public string? Validacion { get; set; } = string.Empty;
    }

    public class CajasTransacValidacionParams
    {
        public string? Caja { get; set; }
        public string? Usuario { get; set; }
        public int? Apertura { get; set; }
        public int? SesionId { get; set; }
        public string? CodServicio { get; set; }
        public decimal? TotalCajas { get; set; }
        public string? Tiquete { get; set; }
    }

    public class CajasServiciosDatosParams
    {
        public string? Cod_Recaudador { get; set; }
        public string? Cod_Servicio { get; set; }
        public decimal? Monto { get; set; }
        public string? Cod_Caja { get; set; }
    }

    /// <summary>
    /// Respuesta de spCajas_ServiciosDatos. Los nombres JSON van en PascalCase
    /// para coincidir con CajasServiciosDatosResult del frontend (la serialización
    /// por defecto del API es camelCase y dejaba los campos en undefined).
    /// </summary>
    public class CajasServiciosDatosResult
    {
        [JsonPropertyName("Cod_Servicio")]
        public string? Cod_Servicio { get; set; }
        [JsonPropertyName("Cod_Recaudador")]
        public string? Cod_Recaudador { get; set; }
        [JsonPropertyName("Cod_Concepto")]
        public string? Cod_Concepto { get; set; }
        [JsonPropertyName("ServicioDesc")]
        public string? ServicioDesc { get; set; }
        [JsonPropertyName("RecaudadorDesc")]
        public string? RecaudadorDesc { get; set; }
        [JsonPropertyName("Cod_Cuenta")]
        public string? Cod_Cuenta { get; set; }
        [JsonPropertyName("Cod_Cuenta_Comision")]
        public string? Cod_Cuenta_Comision { get; set; }
        [JsonPropertyName("Cod_Cuenta_IV")]
        public string? Cod_Cuenta_IV { get; set; }
        [JsonPropertyName("Mnt_Bruto")]
        public decimal? Mnt_Bruto { get; set; }
        [JsonPropertyName("Comision")]
        public decimal? Comision { get; set; }
        [JsonPropertyName("Impuesto")]
        public decimal? Impuesto { get; set; }
        [JsonPropertyName("Mnt_Neto")]
        public decimal? Mnt_Neto { get; set; }
        [JsonPropertyName("Porc_Comision")]
        public decimal? Porc_Comision { get; set; }
        [JsonPropertyName("Porc_Impuesto")]
        public decimal? Porc_Impuesto { get; set; }
        [JsonPropertyName("Comision_Minima")]
        public decimal? Comision_Minima { get; set; }
        [JsonPropertyName("Intercambio")]
        public int? Intercambio { get; set; }
        [JsonPropertyName("Ef_Cta")]
        public string? Ef_Cta { get; set; }
        [JsonPropertyName("Ef_Codigo")]
        public string? Ef_Codigo { get; set; }
        [JsonPropertyName("Cod_Unidad")]
        public string? Cod_Unidad { get; set; }
        [JsonPropertyName("Cod_Centro_Costo")]
        public string? Cod_Centro_Costo { get; set; }
        [JsonPropertyName("Cabys")]
        public string? Cabys { get; set; }
        [JsonPropertyName("Genera_Factura")]
        public int? Genera_Factura { get; set; }
        [JsonPropertyName("Valor_Transito_Valida")]
        public decimal? Valor_Transito_Valida { get; set; }
    }

    public class SifTransaccionInsertParams
    {
        public string? Cod_Transaccion { get; set; }
        public string? Tipo_Documento { get; set; }
        public string? Registro_Usuario { get; set; }
        public string? Cliente_Identificacion { get; set; }
        public string? Cliente_Nombre { get; set; }
        public string? Cod_Concepto { get; set; }
        public decimal? Monto { get; set; }
        public string? Referencia_01 { get; set; }
        public string? Referencia_02 { get; set; }
        public string? Referencia_03 { get; set; }
        public string? Cod_Oficina { get; set; }
        public string? Linea1 { get; set; }
        public string? Linea2 { get; set; }
        public string? Linea3 { get; set; }
        public string? Linea4 { get; set; }
        public string? Detalle { get; set; }
        public string? Documento { get; set; }
        public string? Cod_Caja { get; set; }
        public int? Cod_Apertura { get; set; }
        public int? Id_Sesion { get; set; }
    }

    public class CajasServiciosTransacInsertParams
    {
        public string? Cod_Caja { get; set; }
        public int? Cod_Apertura { get; set; }
        public string? Cod_Recaudador { get; set; }
        public string? Cod_Servicio { get; set; }
        public string? Tipo_Documento { get; set; }
        public string? Cod_Transaccion { get; set; }
        public string? Num_Referencia { get; set; }
        public decimal? Monto { get; set; }
        public decimal? Comision { get; set; }
        public decimal? Impuesto { get; set; }
        public decimal? Neto { get; set; }
        public string? Cod_Divisa { get; set; }
        public decimal? Tipo_Cambio { get; set; }
    }

    public class SifDocsAsientoParams
    {
        public string? Tipo_Documento { get; set; }
        public string? Cod_Transaccion { get; set; }
        public decimal? Mnt_Bruto { get; set; }
        public string? Cod_Divisa { get; set; }
        public decimal? Tipo_Cambio { get; set; }
        public int? Cod_Contabilidad { get; set; }
        public string? Cod_Unidad { get; set; }
        public string? Cod_Centro_Costo { get; set; }
        public string? Ef_Cta { get; set; }
        public string? Referencia_01 { get; set; }
        public string? Referencia_02 { get; set; }
        public string? Referencia_03 { get; set; }
        public short? Divisa_Rev { get; set; } = 0;
        public short? No_Reversa { get; set; } = 0;
    }

    public class SifDocsAsientoResult
    {
        public bool Exito { get; set; }
    }

    public class CajasDesglocePagosDocFinalParams
    {
        public string? Cod_Caja { get; set; }
        public int? Cod_Apertura { get; set; }
        public string? Tiquete { get; set; }
        public string? Usuario { get; set; }
        public string? Tipo_Documento { get; set; }
        public string? Cod_Transaccion { get; set; }
        public string? Cod_Unidad { get; set; }
        public string? Referencia_01 { get; set; }
        public string? Referencia_02 { get; set; }
    }

    public class CajasIntercambioRegistraParams
    {
        public string? Tipo_Documento { get; set; }
        public string? Cod_Transaccion { get; set; }
        public string? Ef_Codigo { get; set; }
        public decimal? Monto { get; set; }
        public string? Ef_Cta { get; set; }
        public string? Cod_Unidad { get; set; }
        public string? Usuario { get; set; }
    }

    public class CajasValoresTransitoRegistraParams
    {
        public string? Tipo_Documento { get; set; }
        public string? Cod_Transaccion { get; set; }
        public string? Cod_Recaudador { get; set; }
        public string? Cod_Servicio { get; set; }
        public string? Cod_Caja { get; set; }
        public int? Cod_Apertura { get; set; }
        public string? Usuario { get; set; }
    }

    public class CajasGeneralTEParams
    {
        public string? Tipo_Documento { get; set; }
        public string? Cod_Transaccion { get; set; }
        public string? Tipo { get; set; } = "T";
    }

    public class CajasReciboDigitalParams
    {
        public string? NumeroDocumento { get; set; }
        public string? TipoDocumento { get; set; }
        public string? TipoComprobante { get; set; }
    }

    /// <summary>
    /// Datos de pantalla para aplicar un concepto de cajas.
    /// </summary>
    public class CajasTransaccionAplicarParams
    {
        public string? Usuario { get; set; }
        public string? Cod_Caja { get; set; }
        public int? Cod_Apertura { get; set; }
        public int? Sesion_Id { get; set; }
        public string? Cod_Oficina { get; set; }
        public int? Cod_Contabilidad { get; set; }
        public string? Cliente_Identificacion { get; set; }
        public string? Cliente_Nombre { get; set; }
        public string? Cod_Recaudador { get; set; }
        public string? Cod_Servicio { get; set; }
        public string? Num_Referencia { get; set; }
        public string? Detalle { get; set; }
        public string? Tipo_Documento { get; set; }
        public string? Cod_Divisa { get; set; }
        public decimal? Monto { get; set; }
        public decimal? Total_Cajas { get; set; }
        public string? Tiquete { get; set; }
        public string? Tipo_Comprobante { get; set; }
        public bool? Recibo_Digital { get; set; }
    }

    public class CajasTransaccionAplicarResult
    {
        [JsonPropertyName("Tipo_Documento")]
        public string? Tipo_Documento { get; set; }
        [JsonPropertyName("Cod_Transaccion")]
        public string? Cod_Transaccion { get; set; }
        [JsonPropertyName("Advertencias")]
        public string? Advertencias { get; set; }
        [JsonPropertyName("Documento_Electronico")]
        public string? Documento_Electronico { get; set; }
        [JsonPropertyName("Errores_Emision")]
        public string? Errores_Emision { get; set; }
    }
}
