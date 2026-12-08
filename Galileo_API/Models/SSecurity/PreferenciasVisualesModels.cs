namespace Galileo.Models.Security
{
    public sealed class PreferenciasVisualesDto
    {
        public string Preset { get; set; } = "Aura";
        public string Primary { get; set; } = "blue";
        public string SurfaceLight { get; set; } = "slate";
        public string SurfaceDark { get; set; } = "soho";
        public bool DarkTheme { get; set; } = true;
        public string MenuMode { get; set; } = "static";
        public string FontSize { get; set; } = "normal";
    }
}
