namespace Galileo.Models.AF
{
    /// <summary>
    /// Permisos de un rol (grupo) de Beneficios en una categoría (AFI_BENE_GRUPO_PERMISOS).
    /// </summary>
    public class BeneGrupoPermisoDto
    {
        public string cod_grupo { get; set; } = string.Empty;
        public string cod_categoria { get; set; } = string.Empty;
        public string? descripcion { get; set; }
        public bool? configurado { get; set; }
        [System.Text.Json.Serialization.JsonRequired]
        public bool i_cambiar_estado { get; set; }
        [System.Text.Json.Serialization.JsonRequired]
        public bool i_modifica_expediente { get; set; }
        [System.Text.Json.Serialization.JsonRequired]
        public bool i_traslado_tesoreria { get; set; }
        [System.Text.Json.Serialization.JsonRequired]
        public bool i_pago_programar { get; set; }
        [System.Text.Json.Serialization.JsonRequired]
        public bool i_pago_aprobar_m { get; set; }
        [System.Text.Json.Serialization.JsonRequired]
        public bool i_pago_realizar { get; set; }
        [System.Text.Json.Serialization.JsonRequired]
        public bool i_ingresar_solicitud { get; set; }
        [System.Text.Json.Serialization.JsonRequired]
        public bool i_periodo { get; set; }
        [System.Text.Json.Serialization.JsonRequired]
        public bool i_pago_consulta { get; set; }
        [System.Text.Json.Serialization.JsonRequired]
        public bool i_aprobar { get; set; }
        [System.Text.Json.Serialization.JsonRequired]
        public bool i_rechazar { get; set; }
        [System.Text.Json.Serialization.JsonRequired]
        public bool i_anular { get; set; }
        [System.Text.Json.Serialization.JsonRequired]
        public bool i_devolver_resolucion { get; set; }
    }
}
