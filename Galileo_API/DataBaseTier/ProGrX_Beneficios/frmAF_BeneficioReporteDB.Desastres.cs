using System.Data;
using System.Globalization;
using Dapper;
using Galileo.Models.AF;
using Galileo.Models.ERROR;

namespace Galileo.DataBaseTier.ProGrX_Beneficios
{
    /// <summary>
    /// Informe de beneficios por desastre y catálogos de la pantalla de informes.
    /// </summary>
    public partial class FrmAfBeneficioReporteDB
    {
        private const string PreguntaTipoDesastre = "Seleccione el tipo de desastre natural o no natural acontecido";
        private const string PreguntaAfectaciones = "Seleccione las principales afectaciones a la infraestructura generadas por el desastre";
        private const string PreguntaOtrasAfectaciones = "Otras afectaciones de la infraestructura";
        private const string PreguntaArticulos = "El desastre generó afectaciones en artículos de primera necesidad?";
        private const string PreguntaOtrosArticulos = "Otros artículos dañados o sustraídos";
        private const string PreguntaFechaEvento = "Fecha del evento";

        private const string FormatoFechaIso = "yyyy-MM-dd";

        private static readonly string[] PreguntasDesastre =
        {
            PreguntaTipoDesastre, PreguntaAfectaciones, PreguntaOtrasAfectaciones,
            PreguntaArticulos, PreguntaOtrosArticulos, PreguntaFechaEvento
        };

        /// <summary>Beneficios de las categorías de desastre que no son desastres: se ofrecen desmarcados.</summary>
        private static readonly HashSet<string> BeneficiosDesmarcados =
            new(StringComparer.OrdinalIgnoreCase) { "UNIVERS", "SEP", "BONO", "SOCIAL" };

        private const string SqlBeneficiosDesastre = @"
            SELECT RTRIM(B.COD_BENEFICIO) AS item, RTRIM(B.DESCRIPCION) AS descripcion
            FROM AFI_BENEFICIOS B
            INNER JOIN AFI_BENE_CATEGORIAS C ON C.COD_CATEGORIA = B.COD_CATEGORIA
            WHERE C.I_DESASTRES = 1
            ORDER BY B.DESCRIPCION";

        private const string SqlEstados = @"
            SELECT RTRIM(COD_ESTADO) AS item, RTRIM(DESCRIPCION) AS descripcion
            FROM AFI_BENE_ESTADOS
            ORDER BY DESCRIPCION";

        private const string SqlFormularios = @"
            SELECT M.ID_FORM AS id_form,
                   RTRIM(M.FRM_TITULO) + ISNULL(' - ' + RTRIM(C.DESCRIPCION), '') AS descripcion
            FROM AFI_BENE_FORM_MAIN_W M
            LEFT JOIN AFI_BENE_CATEGORIAS C ON C.COD_CATEGORIA = M.COD_BENEFICIO
            WHERE ISNULL(M.BORRADO, 0) = 0
            ORDER BY C.DESCRIPCION, M.FRM_TITULO";

        private const string SqlExpedientesDesastre = @"
            SELECT X.* FROM (
                SELECT ISNULL(O.ID_BENEFICIO, 0) AS id_beneficio,
                       REPLICATE('0', CASE WHEN LEN(N.ID_TXT) < 5 THEN 5 - LEN(N.ID_TXT) ELSE 0 END) + N.ID_TXT
                         + RTRIM(O.COD_BENEFICIO)
                         + REPLICATE('0', CASE WHEN LEN(N.CONSEC_TXT) < 5 THEN 5 - LEN(N.CONSEC_TXT) ELSE 0 END) + N.CONSEC_TXT AS expediente,
                       RTRIM(O.CEDULA) AS cedula,
                       RTRIM(ISNULL(S.NOMBRE, O.NOMBRE)) AS nombre,
                       O.REGISTRA_FECHA AS fecha_solicitud,
                       RTRIM(B.DESCRIPCION) AS tipo_desastre,
                       RTRIM(ISNULL(E.DESCRIPCION, O.ESTADO)) AS estado,
                       O.MONTO AS monto
                FROM AFI_BENE_OTORGA O
                INNER JOIN AFI_BENEFICIOS B ON B.COD_BENEFICIO = O.COD_BENEFICIO
                INNER JOIN AFI_BENE_CATEGORIAS C ON C.COD_CATEGORIA = B.COD_CATEGORIA AND C.I_DESASTRES = 1
                CROSS APPLY (SELECT CAST(ISNULL(O.ID_BENEFICIO, 0) AS VARCHAR(12)) AS ID_TXT,
                                    CAST(O.CONSEC AS VARCHAR(12)) AS CONSEC_TXT) N
                LEFT JOIN SOCIOS S ON S.CEDULA = O.CEDULA
                LEFT JOIN AFI_BENE_ESTADOS E ON E.COD_ESTADO = O.ESTADO
                WHERE O.COD_BENEFICIO IN @beneficios
                  AND (@desde IS NULL OR O.REGISTRA_FECHA >= @desde)
                  AND (@hasta IS NULL OR O.REGISTRA_FECHA < @hasta)
                  AND (@estado IS NULL OR O.ESTADO = @estado)
            ) X
            WHERE (@cedula IS NULL OR X.cedula LIKE @cedula)
              AND (@nombre IS NULL OR X.nombre LIKE @nombre)
              AND (@expediente IS NULL OR X.expediente LIKE @expediente)
            ORDER BY X.fecha_solicitud DESC";

        // Un mismo ID_OPCIONES_RSP se reutiliza entre preguntas: la opción se une también por pregunta y respuesta.
        private const string SqlRespuestasDesastre = @"
            SELECT R.ID_BENEFICIO AS id_beneficio,
                   RTRIM(P.PREGUNTA_TITULO) AS pregunta,
                   R.ID_RESPUESTA AS id_respuesta,
                   ISNULL(R.ID_OPCIONES_RSP, 0) AS id_opciones,
                   R.RESPUESTA_VALOR AS valor,
                   O.DESCRIPCION AS opcion
            FROM AFI_BENE_FORM_RESPUESTAS_W R
            INNER JOIN AFI_BENE_FORM_PREGUNTAS_W P ON P.ID_FRM_PREGUNTA = R.ID_FRM_PREGUNTA AND P.ID_FORM = R.ID_FRM
            LEFT JOIN AFI_BENE_FORM_OPRESP_W O ON O.ID_OPCIONES = R.ID_OPCIONES_RSP
                  AND O.ID_FRM_PREGUNTA = R.ID_FRM_PREGUNTA AND O.ID_FRM_RESPUESTA = R.ID_RESPUESTA
            WHERE RTRIM(P.PREGUNTA_TITULO) IN @preguntas
              AND R.ID_BENEFICIO IN (
                    SELECT OT.ID_BENEFICIO
                    FROM AFI_BENE_OTORGA OT
                    INNER JOIN AFI_BENEFICIOS B ON B.COD_BENEFICIO = OT.COD_BENEFICIO
                    INNER JOIN AFI_BENE_CATEGORIAS C ON C.COD_CATEGORIA = B.COD_CATEGORIA AND C.I_DESASTRES = 1
                    WHERE OT.COD_BENEFICIO IN @beneficios)";

        /// <summary>Beneficios de desastre, indicando cuáles van marcados por defecto.</summary>
        public ErrorDto<List<AfiBeneDesastreBeneficioData>> DesastreBeneficioLista_Obtener(int CodCliente)
            => DbHelper.WithConn(CreatePortalDb(), CodCliente, connection =>
            {
                var lista = connection.Query<AfiBeneDesastreBeneficioData>(SqlBeneficiosDesastre).ToList();
                lista.ForEach(b => b.seleccionado = !BeneficiosDesmarcados.Contains(b.item));
                return lista;
            });

        /// <summary>Catálogo de estados de beneficios.</summary>
        public ErrorDto<List<AfiBeneficiosData>> EstadoLista_Obtener(int CodCliente)
            => DbHelper.WithConn(CreatePortalDb(), CodCliente,
                connection => connection.Query<AfiBeneficiosData>(SqlEstados).ToList());

        /// <summary>Formularios dinámicos vigentes, para sus reportes de respuestas.</summary>
        public ErrorDto<List<AfiBeneFormularioItemData>> FormularioLista_Obtener(int CodCliente)
            => DbHelper.WithConn(CreatePortalDb(), CodCliente,
                connection => connection.Query<AfiBeneFormularioItemData>(SqlFormularios).ToList());

        /// <summary>Informe de desastres: una fila por expediente, con las respuestas de su formulario.</summary>
        public ErrorDto<List<AfiBeneDesastreReporteData>> DesastreReporte_Obtener(AfiBeneDesastreFiltros filtros)
            => DbHelper.WithConn(CreatePortalDb(), filtros.codCliente,
                connection => ConsultarDesastres(connection, filtros));

        private static List<AfiBeneDesastreReporteData> ConsultarDesastres(IDbConnection connection, AfiBeneDesastreFiltros filtros)
        {
            var filas = connection.Query<AfiBeneDesastreReporteData>(SqlExpedientesDesastre, new
            {
                filtros.beneficios,
                desde = LeerFecha(filtros.fechaInicio),
                hasta = LeerFecha(filtros.fechaFin)?.AddDays(1),
                estado = TextoONulo(filtros.estado),
                cedula = PatronLike(filtros.cedula),
                nombre = PatronLike(filtros.nombre),
                expediente = PatronLike(filtros.expediente)
            }).ToList();

            if (filas.Count == 0)
            {
                return filas;
            }

            var respuestas = connection
                .Query<AfiBeneDesastreRespuestaData>(SqlRespuestasDesastre, new { preguntas = PreguntasDesastre, filtros.beneficios })
                .ToLookup(r => r.id_beneficio);

            foreach (var fila in filas.Where(f => respuestas.Contains(f.id_beneficio)))
            {
                CompletarConFormulario(fila, respuestas[fila.id_beneficio]);
            }

            return filas;
        }

        private static void CompletarConFormulario(AfiBeneDesastreReporteData fila, IEnumerable<AfiBeneDesastreRespuestaData> respuestas)
        {
            var porPregunta = respuestas
                .GroupBy(r => r.pregunta, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, TextoUltimaRespuesta, StringComparer.OrdinalIgnoreCase);

            string Valor(string pregunta) => porPregunta.GetValueOrDefault(pregunta, string.Empty);

            var tipo = Valor(PreguntaTipoDesastre);
            if (tipo.Length > 0)
            {
                fila.tipo_desastre = tipo;
            }

            fila.afectaciones = Unir(Valor(PreguntaAfectaciones), Valor(PreguntaOtrasAfectaciones));
            fila.articulos = Unir(Valor(PreguntaArticulos), Valor(PreguntaOtrosArticulos));
            fila.fecha_evento = LeerFechaRespuesta(Valor(PreguntaFechaEvento));
        }

        /// <summary>Al volver a guardar un formulario se insertan respuestas nuevas: vale la última.</summary>
        private static string TextoUltimaRespuesta(IEnumerable<AfiBeneDesastreRespuestaData> respuestas)
        {
            var ultima = respuestas
                .GroupBy(r => (r.id_respuesta, r.id_opciones))
                .OrderByDescending(g => g.Key.id_respuesta)
                .ThenByDescending(g => g.Key.id_opciones)
                .First();

            var valores = ultima
                .Select(r => TextoONulo(r.opcion) ?? TextoONulo(r.valor))
                .OfType<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase);

            return string.Join(", ", valores);
        }

        private static string Unir(params string[] partes)
            => string.Join(", ", partes.Where(p => p.Length > 0));

        private static string? TextoONulo(string? valor)
            => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

        private static string? PatronLike(string? valor)
        {
            var texto = TextoONulo(valor);
            return texto == null
                ? null
                : "%" + texto.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]") + "%";
        }

        private static DateTime? LeerFecha(string? valor)
            => TextoONulo(valor) is { } texto
                ? DateTime.ParseExact(texto, FormatoFechaIso, CultureInfo.InvariantCulture)
                : null;

        /// <summary>Las respuestas de tipo fecha se guardan como ISO con hora UTC; solo interesa la fecha.</summary>
        private static DateTime? LeerFechaRespuesta(string valor)
            => valor.Length >= FormatoFechaIso.Length
               && DateTime.TryParseExact(valor[..FormatoFechaIso.Length], FormatoFechaIso,
                   CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha)
                ? fecha
                : null;
    }
}
