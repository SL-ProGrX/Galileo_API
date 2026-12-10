using Galileo.Models.AF;
using Galileo.Models.GA;
using Galileo_Externo.Models.NewFolder;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Galileo.DataBaseTier.ProGrX_Beneficios
{
    public partial class ZohoDB
    {
        // Módulo y tipo con los que v1 guardaba los adjuntos de Zoho en el gestor de documentos.
        private const string ModuloDocumentosBeneficios = "CL_01";
        private const string TipoDocumentoZoho = "999";
        private const int HilosPorConsulta = 100;
        private const int LargoMaximoAviso = 200;
        private const string FormatoFechaDocumento = "yyyy-MM-ddTHH:mm:ss";

        // Zoho devuelve "attachmentCount" como texto.
        private static readonly JsonSerializerOptions _jsonAdjuntosOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            NumberHandling = JsonNumberHandling.AllowReadingFromString
        };

        /// <summary>
        /// Guarda en el expediente recién creado los archivos adjuntos del ticket.
        /// El expediente ya existe, por eso un fallo aquí no anula la importación: se devuelve como aviso
        /// y queda anotado en el ticket. Devuelve una cadena vacía si no hubo problemas.
        /// </summary>
        private string AdjuntosExpediente_Importar(int CodEmpresa, HttpClient httpClient, Ticket ticket, ZohoTicketAdd jsonZoho)
        {
            const string sqlExpediente = "SELECT ISNULL(ID_BENEFICIO, 0) FROM AFI_BENE_OTORGA_INT WHERE ID_ZOHO = @ticket";
            var idBeneficio = DbHelper.ExecuteSingleQuery<int>(
                CreatePortalDb(), CodEmpresa, sqlExpediente, 0, new { ticket = jsonZoho.ticket }).Result;
            var cedula = CfStr(ParseCf(ticket.cf), CampoCedulaZoho)?.Trim();

            if (idBeneficio <= 0 || string.IsNullOrEmpty(cedula))
            {
                return string.Empty;
            }

            var aviso = Adjuntos_Importar(httpClient, new ZohoAdjuntosRequest
            {
                CodEmpresa = CodEmpresa,
                TicketId = jsonZoho.ticket ?? string.Empty,
                Cedula = cedula,
                IdBeneficio = idBeneficio,
                Usuario = jsonZoho.usuario ?? string.Empty
            });

            if (aviso.Length > 0)
            {
                const string sqlAviso = "UPDATE AFI_BENE_OTORGA_INT SET MSJ_INTERFACE = @aviso WHERE ID_ZOHO = @ticket";
                DbHelper.ExecuteNonQuery(CreatePortalDb(), CodEmpresa, sqlAviso, new { aviso, ticket = jsonZoho.ticket });
            }

            return aviso;
        }

        /// <summary>
        /// Descarga los adjuntos de las conversaciones del ticket y los registra como documentos.
        /// </summary>
        private string Adjuntos_Importar(HttpClient httpClient, ZohoAdjuntosRequest request)
        {
            try
            {
                var deskApiBaseUrl = ObtenerEndpointZoho(ZohoDeskApiBaseUrlConfigKey);
                var ticketId = NormalizarTicketId(request.TicketId);
                if (deskApiBaseUrl is null || ticketId is null)
                {
                    return "No se pudieron cargar los documentos de Zoho: falta el endpoint o el ticket no es válido.";
                }

                var adjuntos = Adjuntos_Listar(httpClient, new Uri(deskApiBaseUrl, $"tickets/{ticketId}/threads"));
                var documentos = new FrmGaDocumentosDb(_config);
                var errores = new List<string>();

                // La llave 03 numera los archivos del ticket completo para que no se repita entre conversaciones.
                for (var indice = 0; indice < adjuntos.Count; indice++)
                {
                    var documento = Adjuntos_Documento_Crear(request, adjuntos[indice], indice);
                    var error = Adjunto_Guardar(httpClient, deskApiBaseUrl, adjuntos[indice].href, documento);
                    if (error is null)
                    {
                        var resultado = documentos.Documentos_Insertar(request.CodEmpresa, documento);
                        // -2 indica que ese documento ya estaba registrado.
                        error = resultado.Code == -1 ? resultado.Description : null;
                    }

                    if (error is not null)
                    {
                        errores.Add($"{documento.filename}: {error}");
                    }
                }

                return errores.Count == 0
                    ? string.Empty
                    : Adjuntos_Aviso_Recortar(
                        $"No se cargaron {errores.Count} de {adjuntos.Count} documentos de Zoho. {errores[0]}");
            }
            catch (Exception ex)
            {
                return Adjuntos_Aviso_Recortar($"No se pudieron cargar los documentos de Zoho: {ex.Message}");
            }
        }

        /// <summary>
        /// Reúne los adjuntos de todas las conversaciones del ticket.
        /// </summary>
        private static List<AttachmentsLista> Adjuntos_Listar(HttpClient httpClient, Uri threadsUrl)
        {
            var hilos = Adjuntos_Consultar<AttachmentBase>(httpClient, new Uri($"{threadsUrl}?limit={HilosPorConsulta}"));
            var adjuntos = new List<AttachmentsLista>();

            foreach (var hilo in (hilos?.data ?? []).Where(h => h.attachmentCount > 0))
            {
                var hiloId = NormalizarTicketId(hilo.id ?? string.Empty);
                if (hiloId is null)
                {
                    continue;
                }

                var detalle = Adjuntos_Consultar<TicketAttachments>(httpClient, new Uri($"{threadsUrl}/{hiloId}"));
                adjuntos.AddRange(detalle?.attachments ?? []);
            }

            return adjuntos;
        }

        private static T? Adjuntos_Consultar<T>(HttpClient httpClient, Uri url) where T : class
        {
            var response = httpClient.GetAsync(url).Result;
            if (!response.IsSuccessStatusCode)
            {
                DescartarTokenSiNoAutorizado(response.StatusCode);
                throw new HttpRequestException($"Zoho Desk respondió HTTP {(int)response.StatusCode}");
            }

            var body = response.Content.ReadAsStringAsync().Result;
            return string.IsNullOrWhiteSpace(body)
                ? null
                : JsonSerializer.Deserialize<T>(body, _jsonAdjuntosOptions);
        }

        /// <summary>
        /// Descarga el contenido del adjunto en el documento. Devuelve el motivo si no fue posible.
        /// </summary>
        private static string? Adjunto_Guardar(HttpClient httpClient, Uri deskApiBaseUrl, string href, DocumentosArchivoDto documento)
        {
            // La petición lleva el token, así que solo se envía al mismo servidor de Zoho Desk.
            if (!Uri.TryCreate(href, UriKind.Absolute, out var url) ||
                url.Scheme != Uri.UriSchemeHttps ||
                !string.Equals(url.Host, deskApiBaseUrl.Host, StringComparison.OrdinalIgnoreCase))
            {
                return "la dirección de descarga no es válida";
            }

            var response = httpClient.GetAsync(url).Result;
            if (!response.IsSuccessStatusCode)
            {
                return $"Zoho Desk respondió HTTP {(int)response.StatusCode}";
            }

            documento.filecontent = response.Content.ReadAsByteArrayAsync().Result;
            return documento.filecontent.Length == 0 ? "el archivo llegó vacío" : null;
        }

        private static DocumentosArchivoDto Adjuntos_Documento_Crear(ZohoAdjuntosRequest request, AttachmentsLista adjunto, int indice)
        {
            var ahora = DateTime.Now.ToString(FormatoFechaDocumento, CultureInfo.InvariantCulture);

            // Mismas llaves que consulta el expediente: cédula e id del beneficio.
            return new DocumentosArchivoDto
            {
                moduloid = ModuloDocumentosBeneficios,
                typeid = TipoDocumentoZoho,
                llave_01 = request.Cedula,
                llave_02 = request.IdBeneficio.ToString(CultureInfo.InvariantCulture),
                llave_03 = indice.ToString(CultureInfo.InvariantCulture),
                filename = adjunto.name,
                filetype = Path.GetExtension(adjunto.name).TrimStart('.').ToLowerInvariant(),
                fechaemision = ahora,
                vencimiento = ahora,
                registrofecha = ahora,
                registrousuario = request.Usuario,
                enable = "1"
            };
        }

        private static string Adjuntos_Aviso_Recortar(string aviso)
        {
            return aviso.Length <= LargoMaximoAviso ? aviso : aviso[..LargoMaximoAviso];
        }

        private sealed class ZohoAdjuntosRequest
        {
            public int CodEmpresa { get; init; }
            public string TicketId { get; init; } = string.Empty;
            public string Cedula { get; init; } = string.Empty;
            public int IdBeneficio { get; init; }
            public string Usuario { get; init; } = string.Empty;
        }
    }
}
