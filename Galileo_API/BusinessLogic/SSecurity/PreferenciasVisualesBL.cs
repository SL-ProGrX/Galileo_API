using Galileo.DataBaseTier;
using Galileo.Models.ERROR;
using Galileo.Models.Security;

namespace Galileo.BusinessLogic
{
    public sealed class PreferenciasVisualesBL
    {
        private static readonly HashSet<string> Presets =
        [
            "Aura",
            "Material",
            "Lara",
            "Nora",
        ];

        private static readonly HashSet<string> PrimaryColors =
        [
            "noir",
            "emerald",
            "green",
            "lime",
            "orange",
            "amber",
            "yellow",
            "teal",
            "cyan",
            "sky",
            "blue",
            "indigo",
            "violet",
            "purple",
            "fuchsia",
            "pink",
            "rose",
        ];

        private static readonly HashSet<string> Surfaces =
        [
            "slate",
            "gray",
            "zinc",
            "neutral",
            "stone",
            "soho",
            "viva",
            "ocean",
            "taupe",
            "mauve",
            "blue-gray",
            "sage",
        ];

        private readonly PreferenciasVisualesDB _db;

        public PreferenciasVisualesBL(IConfiguration config, bool esSSecurity = false)
        {
            _db = new PreferenciasVisualesDB(config, esSSecurity);
        }

        public ErrorDto<PreferenciasVisualesDto> Obtener(int userId)
        {
            return _db.Obtener(userId);
        }

        public ErrorDto Guardar(
            int userId,
            PreferenciasVisualesDto request)
        {
            return Validar(userId, request) ?? _db.Guardar(userId, request);
        }

        public ErrorDto GuardarInicial(int userId, PreferenciasVisualesDto request)
        {
            return Validar(userId, request) ?? _db.GuardarInicial(userId, request);
        }

        private static ErrorDto? Validar(int userId, PreferenciasVisualesDto request)
        {
            if (userId <= 0 || request is null)
            {
                return new ErrorDto
                {
                    Code = -1,
                    Description = "La solicitud de preferencias no es válida.",
                };
            }

            if (!Presets.Contains(request.Preset) ||
                !PrimaryColors.Contains(request.Primary) ||
                !Surfaces.Contains(request.SurfaceLight) ||
                !Surfaces.Contains(request.SurfaceDark) ||
                request.MenuMode is not ("static" or "overlay") ||
                request.FontSize is not ("compact" or "normal" or "large"))
            {
                return new ErrorDto
                {
                    Code = -1,
                    Description = "La configuración visual contiene opciones no permitidas.",
                };
            }

            return null;
        }
    }
}
