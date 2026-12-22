namespace Galileo.Models.ProGrX.Clientes
{
    /// <summary>Largo exacto de la identificación por tipo (AFI_TIPOS_IDS).</summary>
    public class AfTipoIdLargoDto
    {
        public int TipoId { get; set; }
        public int Largo { get; set; }
        /// <summary>Largo del campo DIMEX; solo viene cuando el parámetro DIMEX está activo.</summary>
        public int? LargoDimex { get; set; }
    }
}
