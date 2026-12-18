namespace Galileo.Models.AF
{
    /// <summary>
    /// Permisos de usuario por categoría de beneficios (columnas I_* de AFI_BENE_GRUPOS_ROLES).
    /// </summary>
    public enum BenePermiso
    {
        CambiarEstado,
        ModificaExpediente,
        TrasladoTesoreria,
        PagoProgramar,
        PagoAprobarM,
        PagoRealizar,
        IngresarSolicitud,
        Periodo,
        PagoConsulta,
        Aprobar,
        Rechazar,
        Anular,
        DevolverResolucion
    }

    /// <summary>
    /// Fila de permisos de un usuario en una categoría (AFI_BENE_GRUPOS_ROLES).
    /// </summary>
    public class BenePermisoFila
    {
        public string COD_CATEGORIA { get; set; } = string.Empty;
        public short I_CAMBIAR_ESTADO { get; set; }
        public short I_MODIFICA_EXPEDIENTE { get; set; }
        public short I_TRASLADO_TESORERIA { get; set; }
        public short I_PAGO_PROGRAMAR { get; set; }
        public short I_PAGO_APROBAR_M { get; set; }
        public short I_PAGO_REALIZAR { get; set; }
        public short I_INGRESAR_SOLICITUD { get; set; }
        public short I_PERIODO { get; set; }
        public short I_PAGO_CONSULTA { get; set; }
        public short I_APROBAR { get; set; }
        public short I_RECHAZAR { get; set; }
        public short I_ANULAR { get; set; }
        public short I_DEVOLVER_RESOLUCION { get; set; }
    }
}
