namespace Galileo.Models.ProGrX.Cajas
{
    public class CajaSesionDto
    {
        public int SesionId { get; set; }
        public string? Cedula { get; set; }
        public string? Nombre { get; set; }
    }

    public class CajasSesionFinalizaRequestDto
    {
        public int SesionId { get; set; }
        public string? Usuario { get; set; }
    }

    public sealed class CajasSesionDto
    {
        public int id_sesion { get; set; }
        public string? cod_usuario { get; set; }
        public string? estado { get; set; }
        public string? identificacion { get; set; }
        public DateTime fecha_inicio { get; set; }
        public DateTime fecha_finalizacion { get; set; }
        public string? cod_caja { get; set; }
        public int cod_apertura { get; set; }
        public int tipo_id { get; set; }
        public string? tipoId_Desc { get; set; }
        public string? nombre { get; set; }
        public string? estado_desc { get; set; }
        public int roe { get; set; }
    }

    public sealed class CajasSesionFinalizaResultDto
    {
        public int roe { get; set; }
    }

    public sealed class CajasSesionMovimientosDto
    {
        public string? tipo_documento { get; set; }
        public string? cod_transaccion { get; set; }
        public string? cod_concepto { get; set; }
        public int cod_apertura { get; set; }
        public string? cod_caja { get; set; }
        public string? cliente_identificacion { get; set; }
        public string? cliente_nombre { get; set; }
        public decimal monto { get; set; }
        public DateTime registro_fecha { get; set; }
        public string? registro_usuario { get; set; }
        public string? documento_desc { get; set; }
        public string? concepto_desc { get; set; }
        public string? referencia_01 { get; set; }
        public string? referencia_02 { get; set; }
        public string? referencia_03 { get; set; }
    }

    public sealed class CajasSesionIniciaRequestDto
    {
        public string caja { get; set; } = string.Empty;
        public int apertura { get; set; } = 0;
        public int tipoId { get; set; } = 0;
        public string cedula { get; set; } = string.Empty;
        public string nombre { get; set; } = string.Empty;
        public string clienteId { get; set; } = string.Empty;
    }
}
