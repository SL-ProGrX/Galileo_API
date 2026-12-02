using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX.Creditos;
using Microsoft.Data.SqlClient;
using System.Data;

namespace Galileo_API.DataBaseTier.ProGrX.Creditos
{
    public partial class FrmCrComitesAprobacionesDB
    {
        private static ErrorDto ValidarFiltrosSolicitud(CrComitesAprobacionesSolicitudRequest request)
        {
            if (request == null || request.id_comite < 0)
            {
                return DbHelper.ErrorResponse("El comite indicado no es valido.", -2);
            }

            if (!EsSolicitud(request.tipo_caso) && !request.tipo_caso.Trim().Equals("E", StringComparison.OrdinalIgnoreCase))
            {
                return DbHelper.ErrorResponse("Debe indicar un tipo de caso valido.", -2);
            }

            return DbHelper.OkResponse(string.Empty);
        }

        private static CrComitesAprobacionesSolicitud MapSolicitudConsulta(IDictionary<string, object> datos)
        {
            return new CrComitesAprobacionesSolicitud
            {
                id_comite = EnteroConsulta(datos, "ID_COMITE"),
                semaforo = TextoConsulta(datos, "SEMAFORO"),
                expediente = TextoConsulta(datos, "EXPEDIENTE", "ESTUDIO", "OPERACION", "ID_SOLICITUD", "COD_PREANALISIS"),
                usuario = TextoConsulta(datos, "USUARIO", "USERREC"),
                cedula = TextoConsulta(datos, "CEDULA", "IDENTIFICACION"),
                nombre = TextoConsulta(datos, "NOMBRE"),
                codigo = TextoConsulta(datos, "CODIGO", "LINEA", "COD_LINEA"),
                monto = DecimalConsulta(datos, "MONTO", "MONTOSOL"),
                cuota = DecimalConsulta(datos, "CUOTA"),
                plazo = EnteroConsulta(datos, "PLAZO"),
                tasa = DecimalConsulta(datos, "TASA", "INT"),
                estado = TextoConsulta(datos, "ESTADO"),
                fecha = FechaConsulta(datos, "FECHA", "FECHASOL", "FECHA_CREACION"),
                garantia = TextoConsulta(datos, "GARANTIA", "COD_GARANTIA"),
                garantia_desc = TextoConsulta(datos, "GARANTIA_DESC", "DESCRIPCION_GARANTIA", "GARANTIA_DESCRIPCION", "GARANTIA"),
                estado_v2 = TextoConsulta(datos, "ESTADO_V2"),
                acta = TextoConsulta(datos, "ACTA")
            };
        }

        private static string TextoConsulta(IDictionary<string, object> datos, params string[] campos)
        {
            var valor = ValorConsulta(datos, campos);
            return valor == null || valor == DBNull.Value
                ? string.Empty
                : Convert.ToString(valor)?.Trim() ?? string.Empty;
        }

        private static decimal DecimalConsulta(IDictionary<string, object> datos, params string[] campos)
        {
            var valor = ValorConsulta(datos, campos);
            return valor == null || valor == DBNull.Value ? 0 : Convert.ToDecimal(valor);
        }

        private static int EnteroConsulta(IDictionary<string, object> datos, params string[] campos)
        {
            var valor = ValorConsulta(datos, campos);
            return valor == null || valor == DBNull.Value ? 0 : Convert.ToInt32(valor);
        }

        private static DateTime? FechaConsulta(IDictionary<string, object> datos, params string[] campos)
        {
            var valor = ValorConsulta(datos, campos);
            return valor == null || valor == DBNull.Value ? null : Convert.ToDateTime(valor);
        }

        private static object? ValorConsulta(IDictionary<string, object> datos, IEnumerable<string> campos)
        {
            foreach (var campo in campos)
            {
                if (TryGetCampo(datos, campo, out var valor))
                {
                    return valor;
                }
            }

            return null;
        }

        // VB6 (sbDeudas_Load): spCrd_Comites_Caso_Deudas_Rsm cedula, estudioCredito
        // devuelve Saldo, Cuota y DEDUCCIONES.
        private static void CR_ComitesAprobaciones_Deudas_CargarResumen(
            IDbConnection conn,
            string cedula,
            string tipoCaso,
            string operacion,
            CrComitesAprobacionesDeudasResponse response)
        {
            var estudioCredito = ObtenerCodPreanalisis(conn, tipoCaso, operacion);

            var resumen = conn.QueryFirstOrDefault(
                "exec spCrd_Comites_Caso_Deudas_Rsm @cedula, @estudio",
                new { cedula, estudio = estudioCredito });
            if (resumen == null)
            {
                return;
            }

            var datos = (IDictionary<string, object>)resumen;
            response.total_saldo = Decimal(datos, "Saldo");
            response.total_cuota = Decimal(datos, "Cuota");
            response.deducciones = Decimal(datos, "DEDUCCIONES");
        }

        private static string ObtenerCodPreanalisis(IDbConnection conn, string tipoCaso, string operacion)
        {
            if (!EsSolicitud(tipoCaso))
            {
                return operacion?.Trim() ?? string.Empty;
            }

            const string sql = @"
                select isnull(COD_PREANALISIS, 0)
                from CRD_PREA_PREANALISIS
                where TIPO_PREANALISIS = 'E'
                  and ID_SOLICITUD = @id_solicitud;";

            return conn.QueryFirstOrDefault<string>(
                sql,
                new { id_solicitud = operacion?.Trim() ?? string.Empty }) ?? string.Empty;
        }

        private static List<CrComitesAprobacionesDeuda> CR_ComitesAprobaciones_Deudas_CargarLista(IDbConnection conn, string cedula)
        {
            // VB6 (sbCargaGridDeudas): spSys_Consulta_Integrada_Creditos cedula, 'A'
            const string sqlLista = "exec spSys_Consulta_Integrada_Creditos @cedula, 'A'";
            return conn.Query(sqlLista, new { cedula })
                .Select(CR_ComitesAprobaciones_Deudas_MapearRow)
                .ToList();
        }

        private static CrComitesAprobacionesRefundicion CR_ComitesAprobaciones_Refundiciones_MapearRow(IDictionary<string, object> datos)
        {
            var valores = datos.Values.ToList();

            return new CrComitesAprobacionesRefundicion
            {
                operacion = ValorTexto(valores, 0),
                linea = ValorTexto(valores, 1),
                plazo = ValorDecimal(valores, 2),
                monto = ValorDecimal(valores, 3),
                refundicion = ValorDecimal(valores, 4),
                cuota = ValorDecimal(valores, 5),
                tipo_movimiento = ValorTexto(valores, 6),
                interes_corriente = ValorDecimal(valores, 7),
                interes_moratorio = ValorDecimal(valores, 8),
                principal = ValorDecimal(valores, 9),
                cargos = ValorDecimal(valores, 10),
                polizas = ValorDecimal(valores, 11),
                garantia = ValorTexto(valores, 12),
            };
        }

        private static string ValorTexto(IList<object> valores, int indice)
        {
            return indice < valores.Count && valores[indice] != null && valores[indice] != DBNull.Value
                ? Convert.ToString(valores[indice])?.Trim() ?? string.Empty
                : string.Empty;
        }

        private static decimal ValorDecimal(IList<object> valores, int indice)
        {
            if (indice >= valores.Count || valores[indice] == null || valores[indice] == DBNull.Value)
            {
                return 0;
            }

            return decimal.TryParse(
                Convert.ToString(valores[indice], System.Globalization.CultureInfo.InvariantCulture),
                System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture,
                out var numero) ? numero : 0;
        }

        private static CrComitesAprobacionesDeuda CR_ComitesAprobaciones_Deudas_MapearRow(dynamic row)
        {
            var datos = (IDictionary<string, object>)row;
            return new CrComitesAprobacionesDeuda
            {
                semaforo = CR_ComitesAprobaciones_Deudas_ResolverSemaforo(datos),
                operacion = Texto(datos, "id_solicitud"),
                linea = Texto(datos, "codigo"),
                plazo = Decimal(datos, "plazo"),
                monto = Decimal(datos, "MontoApr"),
                saldo = Decimal(datos, "Saldo"),
                cuota = Decimal(datos, "Cuota"),
                monto_atrasado =
                    Decimal(datos, "MoraInt") +
                    Decimal(datos, "MoraCargos") +
                    Decimal(datos, "MoraPrincipal") +
                    Decimal(datos, "MoraPoliza"),
                primer_deduc = CR_ComitesAprobaciones_Deudas_FormatearPeriodo(datos, "PriDeduc"),
                ultimo_movimiento = CR_ComitesAprobaciones_Deudas_FormatearPeriodo(datos, "FecUlt"),
                termina = CR_ComitesAprobaciones_Deudas_FormatearPeriodo(datos, "Termina"),
                garantia = Texto(datos, "Garantia"),
                estado = Texto(datos, "Estado"),
                proceso = Texto(datos, "Proceso"),
                operacion_referencia = Texto(datos, "Referencia"),
                tasa_original = Decimal(datos, "TasaOriginal"),
                tasa_actual = Decimal(datos, "InteresV"),
            };
        }

        private static string CR_ComitesAprobaciones_Deudas_ResolverSemaforo(IDictionary<string, object> datos)
        {
            var moraCuota = Decimal(datos, "MoraCuota");
            var procesoCod = Texto(datos, "ProcesoCod");
            var estado = Texto(datos, "Estado");
            var referencia = Texto(datos, "Referencia");
            var indicadorCbr = Decimal(datos, "IndicadorCbr");

            if (moraCuota > 0 && procesoCod != "J")
            {
                return "rojo";
            }

            if (procesoCod == "J")
            {
                return "judicial";
            }

            if (!string.IsNullOrWhiteSpace(referencia) && moraCuota == 0)
            {
                return "amarillo";
            }

            if (indicadorCbr > 0)
            {
                return "reversado";
            }

            if (estado.StartsWith('C'))
            {
                return "cancelado";
            }

            return "verde";
        }

        // VB6: Format(valor, "####-##") sobre periodos aaaamm; Termina llega como fecha.
        private static string CR_ComitesAprobaciones_Deudas_FormatearPeriodo(IDictionary<string, object> datos, string campo)
        {
            if (!TryGetCampo(datos, campo, out var valor) || valor == null || valor == DBNull.Value)
            {
                return string.Empty;
            }

            if (valor is DateTime fecha)
            {
                return fecha.ToString("yyyy-MM");
            }

            if (!decimal.TryParse(Convert.ToString(valor, System.Globalization.CultureInfo.InvariantCulture),
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var periodo) || periodo <= 0)
            {
                return string.Empty;
            }

            return periodo.ToString("0000-00");
        }

        private static ErrorDto ValidarResolucion(CrComitesAprobacionesResolucionRequest request)
        {
            if (request == null || request.id_comite <= 0 || string.IsNullOrWhiteSpace(request.acta) || string.IsNullOrWhiteSpace(request.operacion))
            {
                return DbHelper.ErrorResponse("Debe indicar comite, acta y caso.", -2);
            }

            if (!request.usuarios.Any(x => !string.IsNullOrWhiteSpace(x)))
            {
                return DbHelper.ErrorResponse("Debe indicar al menos un usuario autorizador.", -2);
            }

            return DbHelper.OkResponse(string.Empty);
        }

        private static bool EsSolicitud(string tipoCaso)
        {
            return tipoCaso.Trim().Equals("S", StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizarEstado(string estado, out string estadoComite, out int editable)
        {
            editable = 0;
            estadoComite = "APRO";

            switch (estado.Trim().ToUpperInvariant())
            {
                case "P":
                    estadoComite = "PEND";
                    editable = 1;
                    return "P";
                case "D":
                    estadoComite = "DESC";
                    return "D";
                case "V":
                    estadoComite = "PENVB";
                    editable = 1;
                    return "P";
                case "VL":
                    estadoComite = "PNVBL";
                    editable = 1;
                    return "P";
                case "AL":
                    // Aprobado pendiente de liquidacion (linea CRRM): mismo tag que aprobar, queda editable y se guarda como "P".
                    estadoComite = "APLIQ";
                    editable = 1;
                    return "P";
                default:
                    return "A";
            }
        }

        private static string PrimerUsuario(CrComitesAprobacionesResolucionRequest request)
        {
            return UsuarioEnIndice(request, 0);
        }

        private static string UsuarioEnIndice(CrComitesAprobacionesResolucionRequest request, int index)
        {
            return request.usuarios.Count > index ? request.usuarios[index].Trim() : string.Empty;
        }

        private static string Truncar(string valor, int max)
        {
            var texto = valor?.Trim() ?? string.Empty;
            return texto.Length <= max ? texto : texto[..max];
        }

        private static CrComitesAprobacionesDetalle MapDetalle(dynamic? row)
        {
            if (row == null)
            {
                return new CrComitesAprobacionesDetalle();
            }

            var datos = (IDictionary<string, object>)row;
            return new CrComitesAprobacionesDetalle
            {
                caso_id = Texto(datos, "Caso_Id"),
                cedula = Texto(datos, "Cedula"),
                nombre = Texto(datos, "Nombre"),
                membresia = Texto(datos, "Membresia"),
                codigo = Texto(datos, "Codigo"),
                estado_laboral_desc = Texto(datos, "EstadoLaboral_Desc"),
                estado_persona_desc = Texto(datos, "EstadoPersona_Desc"),
                monto = Decimal(datos, "Monto"),
                cuota = Decimal(datos, "Cuota"),
                monto_girado = Decimal(datos, "monto_girado"),
                desembolso_monto = Decimal(datos, "Desembolso_Monto"),
                desembolso_cuota = Decimal(datos, "DESEMBOLSO_CUOTA"),
                refunde_monto = Decimal(datos, "REFUNDE_MONTO"),
                refunde_cuota = Decimal(datos, "REFUNDE_CUOTA"),
                lugar_trabajo = Texto(datos, "LUGAR_TRABAJO"),
                ca = Decimal(datos, "CA"),
                cod_categoria_asociado = Texto(datos, "COD_CATEGORIA_ASOCIADO")
            };
        }

        private static string Texto(IDictionary<string, object> datos, string campo)
        {
            return TryGetCampo(datos, campo, out var valor) ? Convert.ToString(valor)?.Trim() ?? string.Empty : string.Empty;
        }

        private static decimal Decimal(IDictionary<string, object> datos, string campo)
        {
            if (!TryGetCampo(datos, campo, out var valor) || valor == null || valor == DBNull.Value)
            {
                return 0;
            }

            return Convert.ToDecimal(valor);
        }

        private static bool TryGetCampo(IDictionary<string, object> datos, string campo, out object? valor)
        {
            if (datos.TryGetValue(campo, out var directo))
            {
                valor = directo;
                return true;
            }

            var llave = datos.Keys.FirstOrDefault(x => x.Equals(campo, StringComparison.OrdinalIgnoreCase));
            if (llave != null)
            {
                valor = datos[llave];
                return true;
            }

            valor = null;
            return false;
        }
    }
}
