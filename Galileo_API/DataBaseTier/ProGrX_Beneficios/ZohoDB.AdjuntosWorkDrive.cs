using Galileo_Externo.Models.NewFolder;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;

namespace Galileo.DataBaseTier.ProGrX_Beneficios
{
    public partial class ZohoDB
    {
        // Si Zoho:workdrive_refresh_token tiene valor se usa ese; si no, se usa Zoho:refresh_token.
        // Un solo refresh token sirve para ambos servicios cuando se generó con los scopes de Desk y de WorkDrive.
        private const string DeskRefreshTokenConfigKey = "Zoho:refresh_token";
        private const string WorkDriveRefreshTokenConfigKey = "Zoho:workdrive_refresh_token";
        private const string WorkDriveApiBaseUrlConfigKey = "Zoho:workdrive_api_base_url";
        private const string WorkDriveDownloadUrlConfigKey = "Zoho:workdrive_download_url";
        private const int ArchivosPorPaginaWorkDrive = 50;
        private const int ProfundidadMaximaWorkDrive = 3;

        // Enlace de carpeta que Zoho deja en el comentario "Ver Archivos de Solicitud".
        private static readonly Regex _carpetaWorkDriveRegex = new(
            @"https://workdrive\.zoho\.[a-z.]+/folder/(?<id>[A-Za-z0-9]+)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(1));

        /// <summary>
        /// Busca en los comentarios y en la descripción del ticket los enlaces a carpetas de WorkDrive.
        /// </summary>
        private static List<string> WorkDrive_Carpetas_Buscar(string descripcion, List<ZohoComentario> comentarios)
        {
            return comentarios
                .Select(c => c.content ?? string.Empty)
                .Append(descripcion)
                .SelectMany(texto => _carpetaWorkDriveRegex.Matches(texto).Select(m => m.Groups["id"].Value))
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>
        /// Lista los archivos de las carpetas enlazadas. Falla con un motivo claro si WorkDrive no está configurado,
        /// para que el aviso quede en el ticket en lugar de perderse sin avisar.
        /// </summary>
        private ZohoOrigenAdjuntos WorkDrive_Origen_Crear(HttpClient cliente, List<string> carpetas)
        {
            var apiBase = ObtenerEndpointZoho(WorkDriveApiBaseUrlConfigKey);
            var descarga = ObtenerEndpointZoho(WorkDriveDownloadUrlConfigKey);
            if (apiBase is null || descarga is null)
            {
                throw new InvalidOperationException(
                    $"el ticket enlaza carpetas de WorkDrive y falta configurar {WorkDriveApiBaseUrlConfigKey} y {WorkDriveDownloadUrlConfigKey}");
            }

            var claveToken = string.IsNullOrWhiteSpace(_config[WorkDriveRefreshTokenConfigKey])
                ? DeskRefreshTokenConfigKey
                : WorkDriveRefreshTokenConfigKey;
            var token = ObtenerTokenZoho(cliente, out var errorToken, claveToken);
            if (string.IsNullOrEmpty(token))
            {
                throw new InvalidOperationException($"no se pudo obtener el token de WorkDrive ({errorToken})");
            }

            cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Zoho-oauthtoken", token);

            var adjuntos = new List<AttachmentsLista>();
            foreach (var carpeta in carpetas)
            {
                WorkDrive_Archivos_Listar(cliente, new WorkDriveCarpeta(apiBase, descarga, carpeta, 0), adjuntos);
            }

            return new ZohoOrigenAdjuntos(cliente, descarga, adjuntos);
        }

        /// <summary>
        /// Agrega a la lista los archivos de la carpeta, recorriendo también sus subcarpetas hasta una profundidad límite.
        /// </summary>
        private static void WorkDrive_Archivos_Listar(HttpClient cliente, WorkDriveCarpeta carpeta, List<AttachmentsLista> adjuntos)
        {
            var desplazamiento = 0;
            int recibidos;

            do
            {
                var url = new Uri(
                    carpeta.ApiBase,
                    $"files/{carpeta.Id}/files?page%5Blimit%5D={ArchivosPorPaginaWorkDrive}&page%5Boffset%5D={desplazamiento}");
                var pagina = Adjuntos_Consultar<WorkDriveArchivos>(cliente, url, "WorkDrive");
                var archivos = pagina?.data ?? [];
                recibidos = archivos.Count;
                desplazamiento += ArchivosPorPaginaWorkDrive;

                WorkDrive_Archivos_Agregar(cliente, carpeta, archivos, adjuntos);
            }
            while (recibidos == ArchivosPorPaginaWorkDrive);
        }

        private static void WorkDrive_Archivos_Agregar(
            HttpClient cliente,
            WorkDriveCarpeta carpeta,
            List<WorkDriveArchivo> archivos,
            List<AttachmentsLista> adjuntos)
        {
            foreach (var archivo in archivos.Where(a => !string.IsNullOrEmpty(a.id) && a.attributes is not null))
            {
                var atributos = archivo.attributes!;

                if (!atributos.is_folder)
                {
                    adjuntos.Add(new AttachmentsLista
                    {
                        id = archivo.id!,
                        name = atributos.name ?? archivo.id!,
                        href = new Uri(carpeta.DescargaBase, archivo.id!).ToString()
                    });
                }
                else if (carpeta.Profundidad < ProfundidadMaximaWorkDrive)
                {
                    WorkDrive_Archivos_Listar(
                        cliente,
                        carpeta with { Id = archivo.id!, Profundidad = carpeta.Profundidad + 1 },
                        adjuntos);
                }
            }
        }

        private sealed record WorkDriveCarpeta(Uri ApiBase, Uri DescargaBase, string Id, int Profundidad);
    }
}
