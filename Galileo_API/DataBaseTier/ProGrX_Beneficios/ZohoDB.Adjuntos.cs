using Galileo.Models.AF;
using Galileo.Models.ERROR;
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
                Usuario = jsonZoho.usuario ?? string.Empty,
                Descripcion = ticket.Description ?? string.Empty
            });

            if (aviso.Length > 0)
            {
                const string sqlAviso = "UPDATE AFI_BENE_OTORGA_INT SET MSJ_INTERFACE = @aviso WHERE ID_ZOHO = @ticket";
                DbHelper.ExecuteNonQuery(CreatePortalDb(), CodEmpresa, sqlAviso, new { aviso, ticket = jsonZoho.ticket });
            }

            return aviso;
        }

        /// <summary>
        /// Vuelve a cargar los archivos de un ticket que ya se importó como expediente.
        /// Solo agrega documentos: no cambia datos, estado ni pagos del expediente. Los archivos que ya estaban
        /// registrados se omiten, así que se puede repetir sin duplicar. Cuando no hay errores, limpia el aviso anterior.
        /// </summary>
        public ErrorDto Adjuntos_Reimportar(int CodEmpresa, ZohoTicketAdd jsonZoho)
        {
            if (string.IsNullOrEmpty(jsonZoho.ticket))
            {
                return DbHelper.ErrorResponse("El ticket es requerido");
            }

            try
            {
                const string sqlExpediente = "SELECT ISNULL(MAX(ID_BENEFICIO), 0) FROM AFI_BENE_OTORGA_INT WHERE ID_ZOHO = @ticket";
                var idBeneficio = DbHelper.ExecuteSingleQuery<int>(
                    CreatePortalDb(), CodEmpresa, sqlExpediente, 0, new { ticket = jsonZoho.ticket }).Result;
                if (idBeneficio <= 0)
                {
                    return DbHelper.ErrorResponse("El ticket aún no se ha importado como expediente");
                }

                using var httpClient = new HttpClient();
                var token = ObtenerTokenZoho(httpClient, out var tokenError);
                if (string.IsNullOrEmpty(token))
                {
                    return DbHelper.ErrorResponse(string.IsNullOrEmpty(tokenError)
                        ? "No se pudo obtener token de Zoho Desk"
                        : $"No se pudo obtener token de Zoho Desk: {tokenError}");
                }

                var ticket = ObtenerTicketPorId(httpClient, token, jsonZoho.ticket);
                if (ticket is null)
                {
                    return DbHelper.ErrorResponse("Error al obtener el ticket de Zoho Desk");
                }

                var aviso = AdjuntosExpediente_Importar(CodEmpresa, httpClient, ticket, jsonZoho);
                if (aviso.Length == 0)
                {
                    const string sqlLimpiar = "UPDATE AFI_BENE_OTORGA_INT SET MSJ_INTERFACE = NULL WHERE ID_ZOHO = @ticket";
                    DbHelper.ExecuteNonQuery(CreatePortalDb(), CodEmpresa, sqlLimpiar, new { ticket = jsonZoho.ticket });
                }

                return DbHelper.OkResponse($"Documentos importados. {aviso}".TrimEnd());
            }
            catch (Exception ex)
            {
                return DbHelper.ErrorResponse(ex.Message);
            }
        }

        /// <summary>
        /// Descarga los archivos del ticket y los registra como documentos del expediente.
        /// Busca en todos los lugares de Zoho donde puede haber archivos: conversaciones, adjuntos del ticket,
        /// comentarios y las carpetas de WorkDrive enlazadas en comentarios o en la descripción.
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

                var errores = new List<string>();
                var ticketUrl = new Uri(deskApiBaseUrl, $"tickets/{ticketId}");
                var comentarios = Adjuntos_Intentar("comentarios", errores, () => Comentarios_Listar(httpClient, ticketUrl)) ?? [];

                var origenes = new List<ZohoOrigenAdjuntos>
                {
                    new(httpClient, deskApiBaseUrl, Adjuntos_Desk_Reunir(httpClient, ticketUrl, comentarios, errores))
                };

                using var clienteWorkDrive = new HttpClient();
                var carpetas = WorkDrive_Carpetas_Buscar(request.Descripcion, comentarios);
                if (carpetas.Count > 0)
                {
                    var origenWorkDrive = Adjuntos_Intentar("WorkDrive", errores, () => WorkDrive_Origen_Crear(clienteWorkDrive, carpetas));
                    if (origenWorkDrive is not null)
                    {
                        origenes.Add(origenWorkDrive);
                    }
                }

                var total = Adjuntos_Registrar(request, origenes, errores);

                return errores.Count == 0
                    ? string.Empty
                    : Adjuntos_Aviso_Recortar($"Documentos de Zoho: {errores.Count} problema(s) al cargar {total} archivo(s). {errores[0]}");
            }
            catch (Exception ex)
            {
                return Adjuntos_Aviso_Recortar($"No se pudieron cargar los documentos de Zoho: {ex.Message}");
            }
        }

        /// <summary>
        /// Descarga cada archivo de los orígenes y lo registra como documento. Devuelve cuántos archivos intentó cargar.
        /// </summary>
        private int Adjuntos_Registrar(ZohoAdjuntosRequest request, List<ZohoOrigenAdjuntos> origenes, List<string> errores)
        {
            var documentos = new FrmGaDocumentosDb(_config);
            var archivos = origenes.SelectMany(o => o.Adjuntos.Select(a => (Origen: o, Adjunto: a))).ToList();

            // La llave 03 numera los archivos del ticket completo para que no se repita entre orígenes.
            // Los orígenes se agregan siempre en el mismo orden para que un archivo conserve su número.
            for (var indice = 0; indice < archivos.Count; indice++)
            {
                var (origen, adjunto) = archivos[indice];
                var documento = Adjuntos_Documento_Crear(request, adjunto, indice);
                var error = Adjunto_Guardar(origen.Cliente, origen.Servidor, adjunto.href, documento);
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

            return archivos.Count;
        }

        /// <summary>
        /// Ejecuta la consulta de un origen. Si falla, anota el motivo y devuelve null para no perder los demás orígenes.
        /// </summary>
        private static T? Adjuntos_Intentar<T>(string origen, List<string> errores, Func<T> consulta) where T : class
        {
            try
            {
                return consulta();
            }
            catch (Exception ex)
            {
                errores.Add($"{origen}: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Reúne los archivos que Zoho Desk guarda en el ticket: conversaciones, adjuntos directos y comentarios.
        /// </summary>
        private static List<AttachmentsLista> Adjuntos_Desk_Reunir(
            HttpClient httpClient,
            Uri ticketUrl,
            List<ZohoComentario> comentarios,
            List<string> errores)
        {
            var adjuntos = new List<AttachmentsLista>();
            adjuntos.AddRange(Adjuntos_Intentar("conversaciones", errores, () => Adjuntos_DeConversaciones(httpClient, ticketUrl)) ?? []);
            adjuntos.AddRange(Adjuntos_Intentar("adjuntos del ticket", errores, () => Adjuntos_DelTicket(httpClient, ticketUrl)) ?? []);
            adjuntos.AddRange(comentarios.SelectMany(c => c.attachments ?? []));

            // Un mismo archivo puede aparecer en más de un lugar: se carga una sola vez.
            return adjuntos
                .Where(a => !string.IsNullOrEmpty(a.href))
                .DistinctBy(a => a.href)
                .ToList();
        }

        /// <summary>
        /// Adjuntos de las conversaciones del ticket.
        /// </summary>
        private static List<AttachmentsLista> Adjuntos_DeConversaciones(HttpClient httpClient, Uri ticketUrl)
        {
            var threadsUrl = $"{ticketUrl}/threads";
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

        /// <summary>
        /// Archivos adjuntos directamente al ticket (pestaña de adjuntos).
        /// </summary>
        private static List<AttachmentsLista> Adjuntos_DelTicket(HttpClient httpClient, Uri ticketUrl)
        {
            var lista = Adjuntos_Consultar<ZohoListaAdjuntos>(httpClient, new Uri($"{ticketUrl}/attachments?limit={HilosPorConsulta}"));
            return lista?.data ?? [];
        }

        /// <summary>
        /// Comentarios del ticket. Pueden traer archivos adjuntos y enlaces a carpetas de WorkDrive.
        /// </summary>
        private static List<ZohoComentario> Comentarios_Listar(HttpClient httpClient, Uri ticketUrl)
        {
            var lista = Adjuntos_Consultar<ZohoComentarios>(httpClient, new Uri($"{ticketUrl}/comments?limit={HilosPorConsulta}"));
            return lista?.data ?? [];
        }

        private static T? Adjuntos_Consultar<T>(HttpClient httpClient, Uri url, string servicio = "Zoho Desk") where T : class
        {
            var response = httpClient.GetAsync(url).Result;
            if (!response.IsSuccessStatusCode)
            {
                DescartarTokenSiNoAutorizado(response.StatusCode);
                throw new HttpRequestException($"{servicio} respondió HTTP {(int)response.StatusCode}");
            }

            var body = response.Content.ReadAsStringAsync().Result;
            return string.IsNullOrWhiteSpace(body)
                ? null
                : JsonSerializer.Deserialize<T>(body, _jsonAdjuntosOptions);
        }

        /// <summary>
        /// Descarga el contenido del adjunto en el documento. Devuelve el motivo si no fue posible.
        /// </summary>
        private static string? Adjunto_Guardar(HttpClient httpClient, Uri servidor, string href, DocumentosArchivoDto documento)
        {
            // La petición lleva el token, así que solo se envía al mismo servidor del que se listó el archivo.
            if (!Uri.TryCreate(href, UriKind.Absolute, out var url) ||
                url.Scheme != Uri.UriSchemeHttps ||
                !string.Equals(url.Host, servidor.Host, StringComparison.OrdinalIgnoreCase))
            {
                return "la dirección de descarga no es válida";
            }

            var response = httpClient.GetAsync(url).Result;
            if (!response.IsSuccessStatusCode)
            {
                return $"Zoho respondió HTTP {(int)response.StatusCode}";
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

        /// <summary>
        /// Archivos de un servicio de Zoho y el cliente HTTP (con su token) con el que se descargan.
        /// </summary>
        private sealed record ZohoOrigenAdjuntos(HttpClient Cliente, Uri Servidor, List<AttachmentsLista> Adjuntos);

        private sealed class ZohoAdjuntosRequest
        {
            public int CodEmpresa { get; init; }
            public string TicketId { get; init; } = string.Empty;
            public string Cedula { get; init; } = string.Empty;
            public int IdBeneficio { get; init; }
            public string Usuario { get; init; } = string.Empty;
            public string Descripcion { get; init; } = string.Empty;
        }
    }
}
