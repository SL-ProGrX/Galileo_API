using Galileo.Models.AF;
using Galileo_Externo.Models.NewFolder;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Galileo.DataBaseTier.ProGrX_Beneficios
{
    public partial class ZohoDB
    {
        private const string ZohoOrgIdHeader = "orgId";
        private const string ZohoOrgId = "691715214";
        private const string ZohoOAuthUrlConfigKey = "Zoho:oauth_token_url";
        private const string ZohoDeskApiBaseUrlConfigKey = "Zoho:desk_api_base_url";
        private const string CampoCedulaZoho = "cf_numero_de_cedula";
        private const string MensajeCedulaRequerida = "Cédula no puede ser nula...";

        // La búsqueda de Zoho Desk admite hasta 100 registros por consulta y un desplazamiento máximo de 4999.
        private const int TicketsPorPagina = 100;
        private const int DesplazamientoMaximoBusqueda = 4999;
        private const int SegundosMargenToken = 60;
        private const string FormatoFechaZoho = "yyyy-MM-ddTHH:mm:ss.fffZ";

        // Costa Rica mantiene UTC-6 durante el año completo (sin horario de verano).
        private static readonly TimeSpan DesfaseCostaRica = TimeSpan.FromHours(-6);

        // ZohoDB se instancia en cada petición, por eso el access token se conserva de forma estática.
        // Se guarda un token por credencial, porque Desk y WorkDrive usan refresh tokens distintos.
        private static readonly Lock _tokenLock = new();
        private static readonly Dictionary<string, ZohoTokenEnCache> _tokensEnCache = [];

        /// <summary>
        /// Obtiene un ticket puntual de Zoho Desk por su identificador numérico.
        /// </summary>
        private Ticket? ObtenerTicketPorId(HttpClient httpClient, string token, string ticketId)
        {
            try
            {
                var ticketIdNormalizado = NormalizarTicketId(ticketId);
                var deskApiBaseUrl = ObtenerEndpointZoho(ZohoDeskApiBaseUrlConfigKey);
                if (ticketIdNormalizado is null || deskApiBaseUrl is null)
                {
                    return null;
                }

                ConfigurarHeadersZoho(httpClient, token);
                var requestUri = new Uri(deskApiBaseUrl, $"tickets/{ticketIdNormalizado}");
                var response = httpClient.GetAsync(requestUri).Result;

                if (!response.IsSuccessStatusCode)
                {
                    DescartarTokenSiNoAutorizado(response.StatusCode);
                    return null;
                }

                var body = response.Content.ReadAsStringAsync().Result;
                return JsonSerializer.Deserialize<Ticket>(body, _jsonOptions);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Normaliza el identificador de ticket a un segmento formado únicamente por dígitos.
        /// </summary>
        private static string? NormalizarTicketId(string ticketId)
        {
            return ulong.TryParse(
                ticketId.Trim(),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var ticketIdNumerico)
                ? ticketIdNumerico.ToString(CultureInfo.InvariantCulture)
                : null;
        }

        /// <summary>
        /// Obtiene un token de acceso a la API de Zoho Desk usando credenciales externas a appsettings.
        /// El token se reutiliza mientras siga vigente, porque Zoho limita cuántos se pueden generar.
        /// </summary>
        private string? ObtenerTokenZoho(HttpClient httpClient, out string? errorDetail, string refreshTokenConfigKey = "Zoho:refresh_token")
        {
            errorDetail = null;
            try
            {
                var refreshToken = _config[refreshTokenConfigKey] ?? string.Empty;
                var clientId = _config["Zoho:client_id"] ?? string.Empty;
                var clientSecret = _config["Zoho:client_secret"] ?? string.Empty;
                var grantType = _config["Zoho:grant_type"] ?? "refresh_token";
                var oauthUrl = ObtenerEndpointZoho(ZohoOAuthUrlConfigKey);

                if (string.IsNullOrEmpty(refreshToken) ||
                    string.IsNullOrEmpty(clientId) ||
                    string.IsNullOrEmpty(clientSecret) ||
                    oauthUrl is null)
                {
                    errorDetail = "Falta configurar las credenciales o el endpoint OAuth de Zoho";
                    return null;
                }

                var formData = new Dictionary<string, string>
                {
                    { "refresh_token", refreshToken },
                    { "client_id", clientId },
                    { "client_secret", clientSecret },
                    { "grant_type", grantType }
                };

                // Si cambian las credenciales configuradas, el token guardado deja de usarse.
                var credencial = $"{clientId}|{refreshToken}";

                return ObtenerTokenVigente(credencial, () =>
                {
                    var zohoAuth = SolicitarTokenZoho(httpClient, oauthUrl, formData, out var error);
                    return (zohoAuth, error);
                }, out errorDetail);
            }
            catch (Exception ex)
            {
                errorDetail = ex.Message;
                return null;
            }
        }

        /// <summary>
        /// Devuelve el token guardado si sigue vigente; de lo contrario solicita uno y lo guarda.
        /// </summary>
        private static string? ObtenerTokenVigente(
            string credencial,
            Func<(ZohoModel? Auth, string? Error)> solicitar,
            out string? errorDetail)
        {
            errorDetail = null;
            lock (_tokenLock)
            {
                if (_tokensEnCache.TryGetValue(credencial, out var guardado) &&
                    guardado.VenceUtc > DateTime.UtcNow)
                {
                    return guardado.AccessToken;
                }

                var (zohoAuth, error) = solicitar();
                if (zohoAuth is null)
                {
                    errorDetail = error;
                    return null;
                }

                _tokensEnCache[credencial] = new ZohoTokenEnCache(
                    credencial,
                    zohoAuth.access_token,
                    DateTime.UtcNow.AddSeconds(zohoAuth.expires_in - SegundosMargenToken));

                return zohoAuth.access_token;
            }
        }

        /// <summary>
        /// Solicita a Zoho un token de acceso nuevo.
        /// </summary>
        private static ZohoModel? SolicitarTokenZoho(
            HttpClient httpClient,
            Uri oauthUrl,
            Dictionary<string, string> formData,
            out string? errorDetail)
        {
            errorDetail = null;
            using var content = new FormUrlEncodedContent(formData);
            var response = httpClient.PostAsync(oauthUrl, content).Result;
            var responseString = response.Content.ReadAsStringAsync().Result;
            var zohoAuth = JsonSerializer.Deserialize<ZohoModel>(responseString);

            if (!string.IsNullOrEmpty(zohoAuth?.error))
            {
                errorDetail = $"Zoho devolvió error '{zohoAuth.error}' (HTTP {(int)response.StatusCode})";
                return null;
            }

            if (string.IsNullOrEmpty(zohoAuth?.access_token))
            {
                errorDetail = $"Zoho respondió sin access_token (HTTP {(int)response.StatusCode}): {responseString}";
                return null;
            }

            return zohoAuth;
        }

        /// <summary>
        /// Descarta el token guardado cuando Zoho lo rechaza, para pedir uno nuevo en el siguiente intento.
        /// </summary>
        private static void DescartarTokenSiNoAutorizado(HttpStatusCode statusCode)
        {
            if (statusCode != HttpStatusCode.Unauthorized)
            {
                return;
            }

            lock (_tokenLock)
            {
                _tokensEnCache.Clear();
            }
        }

        /// <summary>
        /// Obtiene tickets de Zoho Desk por departamento y rango de fechas.
        /// Si alguna consulta falla, <paramref name="errorDetail"/> describe el motivo.
        /// </summary>
        private List<AfiBeneTicketsDatos> ObtenerTicketsZoho(
            HttpClient httpClient,
            ZohoTicketsConsultaRequest request,
            out string? errorDetail)
        {
            errorDetail = null;
            var tickets = new List<AfiBeneTicketsDatos>();
            var deskApiBaseUrl = ObtenerEndpointZoho(ZohoDeskApiBaseUrlConfigKey);
            if (deskApiBaseUrl is null)
            {
                errorDetail = "Falta configurar el endpoint de Zoho Desk";
                return tickets;
            }

            ConfigurarHeadersZoho(httpClient, request.Token);

            var (desde, hasta) = ObtenerRangoUtc(request.FechaInicio, request.FechaCorte);
            var searchUrl = new Uri(deskApiBaseUrl, "tickets/search");
            var baseQuery = $"departmentId={Uri.EscapeDataString(request.DepartamentoId)}" +
                $"&createdTimeRange={desde},{hasta}" +
                "&customField1=cf_productos_servicio_al_asociado:Beneficios solidarios" +
                $"&limit={TicketsPorPagina}";

            // "from" es la posición del primer registro a devolver, no el número de página.
            var posicion = 0;
            int total;
            do
            {
                var pagina = ObtenerPaginaTickets(httpClient, $"{searchUrl}?{baseQuery}&from={posicion}", out errorDetail);
                total = pagina?.count ?? 0;
                ProcesarTicketsZoho(pagina, tickets);
                posicion += TicketsPorPagina;
            }
            while (errorDetail is null && posicion < total && posicion <= DesplazamientoMaximoBusqueda);

            if (errorDetail is null && posicion < total)
            {
                errorDetail = $"La búsqueda devuelve {total} tickets y Zoho solo permite consultar {posicion}. Reduzca el rango de fechas.";
            }

            return tickets;
        }

        /// <summary>
        /// Consulta una página de la búsqueda de tickets. Devuelve null si no hay resultados o si hay error.
        /// </summary>
        private static DataModel? ObtenerPaginaTickets(HttpClient httpClient, string url, out string? errorDetail)
        {
            errorDetail = null;
            var response = httpClient.GetAsync(url).Result;
            var body = response.Content.ReadAsStringAsync().Result;

            if (!response.IsSuccessStatusCode)
            {
                DescartarTokenSiNoAutorizado(response.StatusCode);
                errorDetail = $"Zoho Desk respondió HTTP {(int)response.StatusCode}: {body}";
                return null;
            }

            // Zoho responde 204 sin contenido cuando la búsqueda no encuentra tickets.
            return string.IsNullOrWhiteSpace(body)
                ? null
                : JsonSerializer.Deserialize<DataModel>(body, _jsonOptions);
        }

        /// <summary>
        /// Convierte las fechas elegidas en el rango UTC que cubre esos días completos en hora de Costa Rica.
        /// </summary>
        private static (string Desde, string Hasta) ObtenerRangoUtc(DateTime fechaInicio, DateTime fechaCorte)
        {
            var desde = InicioDelDiaEnUtc(fechaInicio);
            var hasta = InicioDelDiaEnUtc(fechaCorte).AddDays(1).AddMilliseconds(-1);

            return (
                desde.ToString(FormatoFechaZoho, CultureInfo.InvariantCulture),
                hasta.ToString(FormatoFechaZoho, CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Devuelve, en UTC, la medianoche de Costa Rica del día al que pertenece la fecha.
        /// </summary>
        private static DateTime InicioDelDiaEnUtc(DateTime fecha)
        {
            var dia = new DateTimeOffset(fecha.ToUniversalTime()).ToOffset(DesfaseCostaRica).Date;
            return new DateTimeOffset(dia, DesfaseCostaRica).UtcDateTime;
        }

        /// <summary>
        /// Obtiene y valida un endpoint HTTPS configurado para Zoho.
        /// </summary>
        private Uri? ObtenerEndpointZoho(string configKey)
        {
            var configuredUrl = _config[configKey];
            return Uri.TryCreate(configuredUrl, UriKind.Absolute, out var endpoint) &&
                   endpoint.Scheme == Uri.UriSchemeHttps
                ? endpoint
                : null;
        }

        /// <summary>
        /// Configura los encabezados comunes de Zoho Desk.
        /// </summary>
        private static void ConfigurarHeadersZoho(HttpClient httpClient, string token)
        {
            httpClient.DefaultRequestHeaders.Remove(ZohoOrgIdHeader);
            httpClient.DefaultRequestHeaders.Add(ZohoOrgIdHeader, ZohoOrgId);
            httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Zoho-oauthtoken", token);
        }

        private sealed record ZohoTokenEnCache(string Credencial, string AccessToken, DateTime VenceUtc);

        private sealed class ZohoTicketsConsultaRequest
        {
            public string Token { get; init; } = string.Empty;
            public string DepartamentoId { get; init; } = string.Empty;
            public DateTime FechaInicio { get; init; }
            public DateTime FechaCorte { get; init; }
        }
    }
}
