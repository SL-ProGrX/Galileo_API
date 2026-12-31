using Dapper;
using Galileo.Models.ERROR;
using Galileo_API.DataBaseTier.ProGrX.Creditos;
using Galileo_API.Models.ProGrX_EstudioCrd;
using System;
using System.Collections.Generic;
using System.Data;

namespace Galileo_API.DataBaseTier.ProGrX_EstudioCrd
{
    public partial class FrmPreaEstudiov2DB
    {
        /// <summary>
        /// Arma el DTO de crédito a partir del recordset.
        /// VB6: sbLigarDatos carga directamente Monto, Plazo, Cuota, Compromiso y
        /// MONTO_POLIZA_* desde spCRDPreaPREANALISIS_T. El recálculo queda reservado
        /// para los cambios explícitos del usuario en Prea_frmPreaEstudiov2_Credito_Recalcular.
        /// </summary>
        private static FrmPreaEstudiov2CreditoDto ConstruirCredito(
            IDictionary<string, object> row,
            string frecuenciaPago)
        {
            var monto = GetDecimal(row, "Monto");
            var plazo = GetInt(row, "Plazo");
            var tasa = GetDecimal(row, "TASA");
            var montoConstruccion = GetDecimal(row, "MONTO_CONSTRUCCION");
            var cuota = GetDecimal(row, "Cuota");
            var compromiso = GetDecimal(row, "COMPROMISO");
            var montoPolizaVida = GetDecimal(row, "MONTO_POLIZA_VIDA");
            var montoPolizaIncendio = GetDecimal(row, "MONTO_POLIZA_INCENDIO");
            var montoPolizaPrenda = GetDecimal(row, "MONTO_POLIZA_VEHICULO");
            var montoPolizaDesempleo = GetDecimal(row, "MONTO_POLIZA_DESEMPLEO");
            var polizaVida = GetBool(row, "APL_POLIZA_VIDA");
            var polizaIncendio = GetBool(row, "apl_poliza_incendio");
            var polizaPrenda = GetBool(row, "APL_POLIZA_VEHICULO");
            var polizaDesempleo = GetBool(row, "APL_POLIZA_DESEMPLEO");

            return new FrmPreaEstudiov2CreditoDto
            {
                linea = GetString(row, "Cod_Linea"),
                destino = GetString(row, "cod_destino"),
                garantia = GetString(row, "GARANTIA"),
                garantia_fondo = GetString(row, "GARANTIA_FND"),
                fiadores = GetInt(row, "NSUB_EXP"),
                no_op_crm = GetString(row, "NUM_OPORT_CRM"),
                monto = monto,
                tasa = tasa,
                plazo = plazo,
                frecuencia_pago = frecuenciaPago,
                cuota = cuota,
                monto_construccion = montoConstruccion,
                poliza_vida = polizaVida,
                poliza_incendio = polizaIncendio,
                poliza_prenda = polizaPrenda,
                poliza_desempleo = polizaDesempleo,
                primera_cuota = GetBool(row, "APL_PRIMER_CUOTA"),
                monto_poliza_vida = montoPolizaVida,
                monto_poliza_incendio = montoPolizaIncendio,
                monto_poliza_prenda = montoPolizaPrenda,
                monto_poliza_desempleo = montoPolizaDesempleo,
                compromiso = compromiso,
                asignado_operacion = GetString(row, "ID_SOLICITUD"),
                cph = GetString(row, "COD_FORMULARIO_CPH"),
                valor_prenda = GetDecimal(row, "MONTO_VALOR_VEHICULO"),
                id_promotor = GetString(row, "Id_Promotor"),
                promotor_desc = GetString(row, "PromotorDesc"),
                oficina = GetString(row, "OFICINA"),
                cod_oficina = GetString(row, "COD_OFICINA"),
                monto_avaluo_cfia = GetDecimal(row, "MONTO_AVALUO_CFIA"),
                dias_interes_gastos_op = GetInt(row, "DIAS_INTERES_GASTOS_OP"),
                cod_capacidad = GetString(row, "COD_CAPACIDAD"),
                cod_endeudamiento = GetString(row, "COD_ENDEUDAMIENTO"),
                cod_garantia_clasificacion = GetString(row, "COD_GARANTIA"),
                cod_historial = GetString(row, "COD_HISTORIAL"),
                cod_mora = GetString(row, "COD_MORA"),
                cic_puntaje = GetString(row, "PUNTOS_CIC_DEUDOR"),
                cic_nivel_historico = GetString(row, "NIVEL_COMPORTAMIENTO_HIST"),
            };
        }

        /// <summary>
        /// Recalcula Cuota/Pólizas/Compromiso a pedido de Angular cuando el usuario
        /// cambia Monto/Plazo/Tasa/Monto Construcción o una póliza. VB6: sbCalcularCuota
        /// (dispara con cambios en txtMonto/txtPlazo/txtTasa) y chkPolizaX_Click.
        /// </summary>
        public ErrorDto<FrmPreaEstudiov2CreditoRecalculoResponse> Prea_frmPreaEstudiov2_Credito_Recalcular(
            int codEmpresa,
            FrmPreaEstudiov2CreditoRecalcularRequest request)
        {
            var result = new ErrorDto<FrmPreaEstudiov2CreditoRecalculoResponse>
            {
                Code = 0,
                Description = "Ok",
                Result = new FrmPreaEstudiov2CreditoRecalculoResponse()
            };

            try
            {
                using var connection = _portalDb.CreateConnection(codEmpresa);

                var tasa = request.tasa;
                var plazo = request.plazo;
                int? plazoMaximo = null;
                var tasaPtsBono = 0m;
                var porMonto = string.Equals(request.origen, "monto", StringComparison.OrdinalIgnoreCase);
                var cedula = request.cedula?.Trim() ?? string.Empty;
                var linea = request.linea?.Trim() ?? string.Empty;
                var garantia = request.garantia?.Trim() ?? string.Empty;
                var expediente = request.cod_preanalisis?.Trim() ?? string.Empty;
                if (!expediente.Contains('-') && PuedeCalcularPlazo(linea, garantia, request.monto, request.garantia_fondo))
                {
                    var persona = ObtenerPersonaCredito(connection, expediente, cedula);
                    (tasa, plazoMaximo, tasaPtsBono) = RecalcularTasaPlazoCatalogo(connection, new CreditoCatalogoCalculoParametros
                    {
                        Linea = linea,
                        Destino = request.destino?.Trim() ?? string.Empty,
                        Garantia = garantia,
                        Fondo = request.garantia_fondo,
                        Contrato = request.contrato,
                        Cedula = cedula,
                        Estado = persona.Estado ?? request.estado ?? string.Empty,
                        EsNuevo = expediente is "" or "0",
                        Monto = request.monto,
                        PlazoActual = porMonto ? 0 : request.plazo,
                        LimiteEdad = ObtenerLimiteEdad(connection, persona, garantia)
                    });
                    plazo = porMonto ? plazoMaximo.Value : Math.Clamp(request.plazo, 0, plazoMaximo.Value);
                }

                var polizaIncendio = request.poliza_incendio;
                var frecuenciaPago = ObtenerFrecuenciaPago(connection, cedula);

                var recalculo = RecalcularCreditoPolizas(
                    connection,
                    new CreditoPolizasCalculoParametros
                    {
                        Monto = request.monto,
                        Plazo = plazo,
                        Tasa = tasa,
                        FrecuenciaPago = frecuenciaPago,
                        MontoConstruccion = request.monto_construccion,
                        Garantia = garantia,
                        PolizaVida = request.poliza_vida,
                        PolizaIncendio = polizaIncendio,
                        PolizaPrenda = request.poliza_prenda,
                        PolizaDesempleo = request.poliza_desempleo
                    });

                result.Result = new FrmPreaEstudiov2CreditoRecalculoResponse
                {
                    tasa = tasa,
                    plazo = plazo,
                    plazo_maximo = plazoMaximo,
                    cuota = recalculo.Cuota,
                    compromiso = recalculo.Compromiso,
                    monto_poliza_vida = recalculo.MontoPolizaVida,
                    monto_poliza_incendio = recalculo.MontoPolizaIncendio,
                    monto_poliza_prenda = recalculo.MontoPolizaPrenda,
                    monto_poliza_desempleo = recalculo.MontoPolizaDesempleo,
                    poliza_incendio = polizaIncendio || recalculo.PolizaIncendioAutoMarcada,
                    tasa_pts_bono = tasaPtsBono,
                    tasa_desde_catalogo = plazoMaximo.HasValue,
                };
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Credito_Recalcular] EXCEPTION: {ex}");
                result.Code = -1;
                result.Description = ex.Message;
                result.Result = new FrmPreaEstudiov2CreditoRecalculoResponse();
            }

            return result;
        }

        /// <summary>
        /// Resultado del recálculo en vivo de Cuota/Pólizas/Compromiso.
        /// VB6: sbCalcularCuota, sbCalculaPolizaDeVida/Incendio/Prenda/Desempleo,
        /// sbCalcularCompromiso (frmPreaEstudiov2.frm ~línea 14835-15092).
        /// </summary>
        private readonly struct CreditoRecalculoResultado
        {
            public CreditoRecalculoResultado(
                decimal cuota,
                decimal montoPolizaVida,
                decimal montoPolizaIncendio,
                decimal montoPolizaPrenda,
                decimal montoPolizaDesempleo,
                decimal compromiso,
                bool polizaIncendioAutoMarcada)
            {
                Cuota = cuota;
                MontoPolizaVida = montoPolizaVida;
                MontoPolizaIncendio = montoPolizaIncendio;
                MontoPolizaPrenda = montoPolizaPrenda;
                MontoPolizaDesempleo = montoPolizaDesempleo;
                Compromiso = compromiso;
                PolizaIncendioAutoMarcada = polizaIncendioAutoMarcada;
            }

            public decimal Cuota { get; }
            public decimal MontoPolizaVida { get; }
            public decimal MontoPolizaIncendio { get; }
            public decimal MontoPolizaPrenda { get; }
            public decimal MontoPolizaDesempleo { get; }
            public decimal Compromiso { get; }
            public bool PolizaIncendioAutoMarcada { get; }
        }

        private sealed class CreditoCatalogoCalculoParametros
        {
            public string Linea { get; init; } = string.Empty;
            public string Destino { get; init; } = string.Empty;
            public string Garantia { get; init; } = string.Empty;
            public string? Fondo { get; init; }
            public string? Contrato { get; init; }
            public string Cedula { get; init; } = string.Empty;
            public string Estado { get; init; } = string.Empty;
            public bool EsNuevo { get; init; }
            public decimal Monto { get; init; }
            public int? LimiteEdad { get; init; }
            public int PlazoActual { get; init; }
        }

        private sealed class CreditoPolizasCalculoParametros
        {
            public decimal Monto { get; init; }
            public int Plazo { get; init; }
            public decimal Tasa { get; init; }
            public string FrecuenciaPago { get; init; } = "M";
            public decimal MontoConstruccion { get; init; }
            public string Garantia { get; init; } = string.Empty;
            public bool PolizaVida { get; init; }
            public bool PolizaIncendio { get; init; }
            public bool PolizaPrenda { get; init; }
            public bool PolizaDesempleo { get; init; }
        }

        /// <summary>
        /// VB6: fxCalcula_Cuota(Monto, Plazo, Interes, Frecuencia) — mValidacion.bas
        /// (PGX DLL Estudio Credito), línea ~656. Fórmula de amortización estándar.
        /// </summary>
        private static decimal CalcularCuota(decimal monto, int plazo, decimal tasa, string frecuencia = "M")
        {
            return monto <= 0m || plazo <= 0
                ? 0m
                : MCobroDb.fxCalcula_Cuota(monto, plazo, tasa, frecuencia);
        }

        private static bool EsFondo(string garantia) =>
            string.Equals(garantia.Trim(), "Y", StringComparison.OrdinalIgnoreCase);

        private static bool PuedeCalcularPlazo(string linea, string garantia, decimal monto, string? fondo) =>
            monto > 0 && !string.IsNullOrWhiteSpace(linea) && !string.IsNullOrWhiteSpace(garantia)
            && (!EsFondo(garantia) || !string.IsNullOrWhiteSpace(fondo));

        private sealed class PersonaCredito
        {
            public DateTime? Nacimiento { get; set; }
            public string? Sexo { get; set; }
            public DateTime? Creacion { get; set; }
            public string? Estado { get; set; }
        }

        private static PersonaCredito ObtenerPersonaCredito(IDbConnection connection, string expediente, string cedula)
        {
            // El expediente conserva la fecha de referencia de la evaluación original.
            const string sql = @"SELECT COALESCE(P.FECHA_NACIMIENTO, S.FECHA_NAC) AS Nacimiento,
                                        COALESCE(NULLIF(RTRIM(P.SEXO), ''), S.SEXO) AS Sexo,
                                        P.FECHA_CREACION AS Creacion, P.ESTADO AS Estado
                                 FROM (SELECT @Cedula AS Cedula) D
                                 LEFT JOIN dbo.SOCIOS S ON S.CEDULA = D.Cedula
                                 LEFT JOIN dbo.CRD_PREA_PREANALISIS P ON P.COD_PREANALISIS = @Expediente
                                      AND P.CEDULA = D.Cedula";
            return connection.QueryFirst<PersonaCredito>(sql, new { Expediente = expediente, Cedula = cedula });
        }

        private static int? ObtenerLimiteEdad(IDbConnection connection, PersonaCredito persona, string garantia,
            ParametrosGlobales? parametros = null)
        {
            if (EdadPensionPreanalisis.Exenta(garantia) || !persona.Nacimiento.HasValue) return null;
            parametros ??= ParametrosGlobales.Leer(connection);
            var regla = new EdadPensionPreanalisis(parametros.Entero("01"), parametros.Entero("02"));
            return regla.MesesDisponibles(persona.Nacimiento.Value, persona.Creacion ?? ObtenerFechaServidor(connection),
                persona.Sexo ?? string.Empty);
        }

        private static void CargarLimitesCredito(IDbConnection connection, FrmPreaEstudiov2CargaResponse estudio,
            IDictionary<string, object>? titular, ParametrosGlobales parametros)
        {
            estudio.catalogos.plazo_maximo = 0;
            if (titular == null) return;

            var linea = GetString(titular, "Cod_Linea");
            var garantia = GetString(titular, "GARANTIA");
            var monto = GetDecimal(titular, "Monto");
            var fondo = GetString(titular, "GARANTIA_FND");
            if (!PuedeCalcularPlazo(linea, garantia, monto, fondo)) return;

            var persona = new PersonaCredito
            {
                Nacimiento = GetDateTime(titular, "fecha_nacimiento"),
                Creacion = GetDateTime(titular, "FECHA_CREACION"),
                Sexo = GetString(titular, "sexo")
            };
            var limites = RecalcularTasaPlazoCatalogo(connection, new CreditoCatalogoCalculoParametros
            {
                Linea = linea,
                Destino = GetString(titular, "cod_destino"),
                Garantia = garantia,
                Fondo = fondo,
                Contrato = titular.ContainsKey("GARANTIA_FND_CONTRATO")
                    ? GetString(titular, "GARANTIA_FND_CONTRATO") : estudio.credito.contrato,
                LimiteEdad = ObtenerLimiteEdad(connection, persona, garantia, parametros),
                Cedula = GetString(titular, ColCedula),
                Estado = GetString(titular, "Estado"),
                Monto = monto,
                PlazoActual = GetInt(titular, "Plazo")
            });
            estudio.catalogos.plazo_maximo = limites.plazoMaximo;
            estudio.catalogos.tasa_linea = limites.tasa;
        }

        /// <summary>VB6: fxBonoMembresia(cedula, linea, garantia, destino, plazo) —
        /// mValidacion.bas línea 355-383: SELECT dbo.fxCrdTasaBonifica(...).</summary>
        private static decimal CalcularBonoMembresia(
            IDbConnection connection, string cedula, string linea, string garantia, string destino, int plazo)
        {
            if (string.IsNullOrWhiteSpace(cedula) || string.IsNullOrWhiteSpace(linea) || string.IsNullOrWhiteSpace(garantia))
            {
                return 0m;
            }

            const string sql = "SELECT dbo.fxCrdTasaBonifica(@Cedula, @Linea, @Garantia, @Destino, @Plazo)";
            return connection.QueryFirstOrDefault<decimal?>(sql, new
            {
                Cedula = cedula,
                Linea = linea,
                Garantia = garantia,
                Destino = destino ?? string.Empty,
                Plazo = plazo
            }) ?? 0m;
        }

        // El monto determina el tramo. Al cambiar el plazo, el bono de tasa usa el plazo efectivo.
        private static (decimal tasa, int plazoMaximo, decimal tasaPtsBono) RecalcularTasaPlazoCatalogo(
            IDbConnection connection, CreditoCatalogoCalculoParametros parametros)
        {
            var rango = RangoCredito.Consultar(connection, parametros.Linea, parametros.Monto,
                parametros.Destino, parametros.Garantia, parametros.Cedula);
            var fondo = EsFondo(parametros.Garantia) && !string.IsNullOrWhiteSpace(parametros.Fondo)
                ? ObtenerCalculoFondo(connection, parametros.Cedula, parametros.Fondo.Trim(), parametros.Contrato?.Trim())
                : null;
            var plazo = rango.PlazoMaximo(parametros.EsNuevo, parametros.Estado, parametros.LimiteEdad,
                fondo?.aplica_plazo == true ? fondo.plazo : null);
            if (fondo?.aplica_tasa == true)
                return (fondo.tasa, plazo, 0m);
            var tasa = rango.Tasa;

            // La tasa conserva su regla de estados, independiente del tope de plazo en altas.
            if (plazo == 0 || !rango.AsociadoActivo || !RangoCredito.PermiteBonificacion(parametros.Estado))
                return (tasa, plazo, 0m);

            var plazoEfectivo = parametros.PlazoActual > 0 ? Math.Min(parametros.PlazoActual, plazo) : plazo;
            var bono = CalcularBonoMembresia(connection, parametros.Cedula, parametros.Linea,
                parametros.Garantia, parametros.Destino, plazoEfectivo);
            bono = Math.Clamp(bono, 0m, Math.Max(0m, tasa));
            return (tasa - bono, plazo, bono);
        }

        /// <summary>Para prendarios usa el mismo cálculo de vida que spCRDPreaSolicitudCrd al crear la operación.</summary>
        private static decimal CalcularPolizaVida(IDbConnection connection, decimal monto, string garantia)
        {
            if (monto <= 0)
            {
                return 0m;
            }

            var sql = string.Equals(garantia?.Trim(), "P", StringComparison.OrdinalIgnoreCase)
                ? "SELECT dbo.fxCRDCalculaCuotaPolizaVida(@Monto, 'P')"
                : "SELECT dbo.fxCrd_Prea_Poliza_Vida(@Monto)";
            return connection.QueryFirstOrDefault<decimal?>(sql, new { Monto = monto }) ?? 0m;
        }

        /// <summary>
        /// VB6: dbo.fxCrd_Prea_Poliza_Incendio(Monto) — sbCalculaPolizaDeIncendio, línea ~14992.
        /// Usa MontoConstruccion si es &gt; 1000, si no usa Monto del crédito.
        /// </summary>
        private static decimal CalcularPolizaIncendio(IDbConnection connection, decimal monto, decimal montoConstruccion)
        {
            if (monto <= 0)
            {
                return 0m;
            }

            var montoBase = montoConstruccion > 1000 ? montoConstruccion : monto;
            const string sql = "SELECT dbo.fxCrd_Prea_Poliza_Incendio(@MontoBase)";
            return connection.QueryFirstOrDefault<decimal?>(sql, new { MontoBase = montoBase }) ?? 0m;
        }

        /// <summary>VB6: dbo.fxCrd_Prea_Poliza_Vehiculo(Monto) — sbCalculaPolizaDePrenda, línea ~15026.</summary>
        private static decimal CalcularPolizaPrenda(IDbConnection connection, decimal monto)
        {
            if (monto <= 0)
            {
                return 0m;
            }

            const string sql = "SELECT dbo.fxCrd_Prea_Poliza_Vehiculo(@Monto)";
            return connection.QueryFirstOrDefault<decimal?>(sql, new { Monto = monto }) ?? 0m;
        }

        /// <summary>
        /// VB6: dbo.fxCrd_Prea_Poliza_Desempleo(Cuota + PolizaVida + PolizaIncendio) —
        /// sbCalculaPolizaDesempleo, línea ~15053.
        /// </summary>
        private static decimal CalcularPolizaDesempleo(IDbConnection connection, decimal cuota, decimal montoPolizaVida, decimal montoPolizaIncendio)
        {
            if (cuota <= 0)
            {
                return 0m;
            }

            var monto = cuota + montoPolizaVida + montoPolizaIncendio;
            const string sql = "SELECT dbo.fxCrd_Prea_Poliza_Desempleo(@Monto)";
            return connection.QueryFirstOrDefault<decimal?>(sql, new { Monto = monto }) ?? 0m;
        }

        /// <summary>
        /// Recalcula Cuota, montos de pólizas y Compromiso en vivo, replicando la cadena
        /// sbCalcularCuota -&gt; sbCalculaPolizaDeVida/Incendio/Prenda/Desempleo -&gt;
        /// sbCalcularCompromiso de VB6. Se aplica siempre (no solo Estado R/P) porque así
        /// se observó en pantalla contra datos reales de LAB04 (expediente 5424).
        /// </summary>
        private static CreditoRecalculoResultado RecalcularCreditoPolizas(
            IDbConnection connection,
            CreditoPolizasCalculoParametros parametros)
        {
            var cuota = CalcularCuota(parametros.Monto, parametros.Plazo, parametros.Tasa, parametros.FrecuenciaPago);

            // VB6 (sbCalculaPolizaDeIncendio ~línea 14999): si hay Monto Construcción y el
            // checkbox está sin marcar, lo marca automáticamente.
            var autoMarcada = false;
            var polizaIncendio = parametros.PolizaIncendio;
            if (parametros.MontoConstruccion > 0 && !polizaIncendio)
            {
                polizaIncendio = true;
                autoMarcada = true;
            }

            var montoPolizaVida = parametros.PolizaVida
                ? CalcularPolizaVida(connection, parametros.Monto, parametros.Garantia)
                : 0m;
            var montoPolizaIncendio = polizaIncendio
                ? CalcularPolizaIncendio(connection, parametros.Monto, parametros.MontoConstruccion)
                : 0m;
            var montoPolizaPrenda = parametros.PolizaPrenda ? CalcularPolizaPrenda(connection, parametros.Monto) : 0m;
            var montoPolizaDesempleo = parametros.PolizaDesempleo
                ? CalcularPolizaDesempleo(connection, cuota, montoPolizaVida, montoPolizaIncendio)
                : 0m;

            var compromiso = cuota + montoPolizaVida + montoPolizaIncendio + montoPolizaDesempleo + montoPolizaPrenda;

            return new CreditoRecalculoResultado(
                cuota,
                montoPolizaVida,
                montoPolizaIncendio,
                montoPolizaPrenda,
                montoPolizaDesempleo,
                compromiso,
                autoMarcada);
        }

        /// <summary>
        /// VB6: txtCedula_LostFocus / SbCargaCreditoFrecuenciaPago carga
        /// isnull(I.Frecuencia,'M') como mFrecuenciaPago desde socios + Instituciones.
        /// </summary>
        private static string ObtenerFrecuenciaPago(IDbConnection connection, string cedula)
        {
            if (string.IsNullOrWhiteSpace(cedula))
            {
                return "M";
            }

            const string sql = @"
                SELECT ISNULL(I.Frecuencia, 'M')
                FROM socios S
                LEFT JOIN Instituciones I ON S.cod_institucion = I.cod_Institucion
                WHERE S.cedula = @Cedula";

            var frecuencia = connection.QueryFirstOrDefault<string>(
                sql,
                new { Cedula = cedula.Trim() });

            return string.IsNullOrWhiteSpace(frecuencia) ? "M" : frecuencia.Trim();
        }
    }
}
