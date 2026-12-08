using System.Data;
using System.Globalization;
using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX.Cajas;

namespace Galileo_API.DataBaseTier.ProGrX.Cajas
{
    /// <summary>
    /// Aplicación completa del concepto de cajas (VB6 frmCajas_Transacciones: fxValida + sbAplicaAbono).
    /// </summary>
    public partial class FrmCajasTransaccionesDb
    {
        /// <summary>
        /// Datos resueltos en el servidor para registrar un movimiento.
        /// </summary>
        private sealed record MovimientoCaja(
            CajasTransaccionAplicarParams Datos,
            CajasServiciosDatosResult Servicio,
            string NumDoc,
            decimal TipoCambio);

        /// <summary>
        /// Valida y aplica un concepto de cajas. El registro contable y de pagos es atómico;
        /// el comprobante electrónico y el recibo digital se emiten después de confirmarlo.
        /// </summary>
        /// <param name="codEmpresa">Código de la empresa.</param>
        /// <param name="param">Datos capturados en la pantalla.</param>
        /// <returns>Documento generado y advertencias.</returns>
        public ErrorDto<CajasTransaccionAplicarResult> CajasTransacciones_Aplicar(int codEmpresa, CajasTransaccionAplicarParams param)
        {
            var mensaje = ValidarAplicacion(param);
            if (mensaje.Length > 0)
                return DbHelper.CreateErrorResponse<CajasTransaccionAplicarResult>(mensaje);

            var validacion = CajasTransacciones_Validacion(codEmpresa, new CajasTransacValidacionParams
            {
                Caja = param.Cod_Caja,
                Usuario = param.Usuario,
                Apertura = param.Cod_Apertura,
                SesionId = param.Sesion_Id,
                CodServicio = param.Cod_Servicio?.Trim(),
                TotalCajas = param.Total_Cajas,
                Tiquete = param.Tiquete
            });

            if (validacion.Code != 0)
                return DbHelper.CreateErrorResponse<CajasTransaccionAplicarResult>(validacion.Description ?? error);
            if (!string.IsNullOrWhiteSpace(validacion.Result?.Validacion))
                return DbHelper.CreateErrorResponse<CajasTransaccionAplicarResult>(validacion.Result.Validacion);

            var registro = RegistrarMovimiento(codEmpresa, param);
            if (registro.Code != 0 || registro.Result == null)
                return DbHelper.CreateErrorResponse<CajasTransaccionAplicarResult>(registro.Description ?? error);

            var result = new CajasTransaccionAplicarResult
            {
                Tipo_Documento = param.Tipo_Documento,
                Cod_Transaccion = registro.Result,
                Advertencias = validacion.Result?.Advertencias
            };
            EmitirComprobantes(codEmpresa, param, result);

            return DbHelper.CreateOkResponse(result);
        }

        private static string ValidarAplicacion(CajasTransaccionAplicarParams param)
        {
            var mensajes = new List<string>();

            if ((param.Monto ?? 0) <= 0)
                mensajes.Add("- El Monto de la Transacción no es valido!");
            if (Math.Round(param.Total_Cajas ?? 0, 2) != Math.Round(param.Monto ?? 0, 2))
                mensajes.Add("- No se ha recaudado en cajas el monto a aplicar!");

            string?[] requeridos =
            [
                param.Usuario, param.Cod_Caja, param.Tipo_Documento, param.Cod_Divisa,
                param.Cod_Recaudador, param.Cod_Servicio, param.Cliente_Identificacion, param.Tiquete
            ];
            if (requeridos.Any(string.IsNullOrWhiteSpace) || param.Cod_Apertura == null || param.Cod_Contabilidad == null)
                mensajes.Add("- Faltan datos de la caja, el cliente o el servicio para aplicar el movimiento.");

            return string.Join(Environment.NewLine, mensajes);
        }

        /// <summary>
        /// Registra documento, servicio, asiento, formas de pago, intercambio y valores en tránsito.
        /// </summary>
        private ErrorDto<string> RegistrarMovimiento(int codEmpresa, CajasTransaccionAplicarParams param)
        {
            return DbHelper.WithConn(_portalDb, codEmpresa, conn =>
            {
                // El consecutivo usa su propia conexión: se solicita antes de abrir la transacción.
                var numDoc = _mRecibos.FxDocumentoConsecutivo(codEmpresa, param.Tipo_Documento!)
                    .ToString(CultureInfo.InvariantCulture);

                conn.Open();
                using var tx = conn.BeginTransaction();

                var mov = PrepararMovimiento(conn, tx, param, numDoc);
                InsertarDocumento(conn, tx, mov);
                RegistrarAsiento(conn, tx, mov);
                RegistrarPagos(conn, tx, mov);

                tx.Commit();
                return numDoc;
            });
        }

        private static MovimientoCaja PrepararMovimiento(
            IDbConnection conn, IDbTransaction tx, CajasTransaccionAplicarParams param, string numDoc)
        {
            var servicio = conn.QueryFirstOrDefault<CajasServiciosDatosResult>(
                SqlServiciosDatos,
                new { param.Cod_Recaudador, param.Cod_Servicio, param.Monto, param.Cod_Caja },
                tx)
                ?? throw new InvalidOperationException("No se encontró la configuración del servicio.");

            var tipoCambio = conn.QueryFirstOrDefault<decimal?>(
                "select dbo.fxCajas_TipoCambio(@Cod_Contabilidad, @Cod_Divisa, dbo.MyGetdate(), 'C')",
                new { param.Cod_Contabilidad, param.Cod_Divisa },
                tx) ?? 1m;

            return new MovimientoCaja(param, servicio, numDoc, tipoCambio);
        }

        private static void InsertarDocumento(IDbConnection conn, IDbTransaction tx, MovimientoCaja mov)
        {
            var (datos, servicio, numDoc, tipoCambio) = mov;
            var referencia = Recortar(datos.Num_Referencia, 30);

            // Documento de referencia de las formas de pago (vAseDocDeposito en VB6).
            var documentoPago = conn.QueryFirstOrDefault<string>(@"
                select top 1 left(X.Documento, 30)
                from (select P.LINEA,
                             rtrim(case when F.TIPO = 'C' then P.CHEQUE_NUMERO else P.NUM_REFERENCIA end) as Documento
                      from CAJAS_DESGLOCE_PAGO P
                      inner join SIF_FORMAS_PAGO F on P.COD_FORMA_PAGO = F.COD_FORMA_PAGO
                      where P.COD_CAJA = @Cod_Caja and P.COD_APERTURA = @Cod_Apertura
                        and P.TICKET = @Tiquete and P.REGISTRO_USUARIO = @Usuario) X
                where isnull(X.Documento, '') <> ''
                order by X.LINEA desc",
                new { datos.Cod_Caja, datos.Cod_Apertura, datos.Tiquete, datos.Usuario },
                tx) ?? string.Empty;

            conn.Execute(SqlTransaccionInsertar, new SifTransaccionInsertParams
            {
                Cod_Transaccion = numDoc,
                Tipo_Documento = datos.Tipo_Documento,
                Registro_Usuario = datos.Usuario,
                Cliente_Identificacion = datos.Cliente_Identificacion,
                Cliente_Nombre = datos.Cliente_Nombre?.Trim(),
                Cod_Concepto = servicio.Cod_Concepto?.Trim(),
                Monto = datos.Monto,
                Referencia_01 = datos.Cod_Recaudador,
                Referencia_02 = datos.Cod_Servicio,
                Referencia_03 = referencia,
                Cod_Oficina = datos.Cod_Oficina,
                Linea1 = Recortar($"{datos.Cod_Recaudador} - {servicio.RecaudadorDesc}", 80),
                Linea2 = Recortar($"N.Ref        ..: {datos.Num_Referencia}", 80),
                Linea3 = $"Divisa       ..: {datos.Cod_Divisa}",
                Linea4 = Recortar($"Concepto/Serv..: {datos.Cod_Servicio} - {servicio.ServicioDesc}", 80),
                Detalle = MProGrxMain.sbSIFCleanTxtInject(datos.Detalle),
                Documento = documentoPago,
                Cod_Caja = datos.Cod_Caja,
                Cod_Apertura = datos.Cod_Apertura,
                Id_Sesion = datos.Sesion_Id
            }, tx);

            conn.Execute(SqlServiciosTransacInsertar, new CajasServiciosTransacInsertParams
            {
                Cod_Caja = datos.Cod_Caja,
                Cod_Apertura = datos.Cod_Apertura,
                Cod_Recaudador = datos.Cod_Recaudador,
                Cod_Servicio = datos.Cod_Servicio,
                Tipo_Documento = datos.Tipo_Documento,
                Cod_Transaccion = numDoc,
                Num_Referencia = referencia,
                Monto = servicio.Mnt_Bruto,
                Comision = servicio.Comision,
                Impuesto = servicio.Impuesto,
                Neto = servicio.Mnt_Neto,
                Cod_Divisa = datos.Cod_Divisa,
                Tipo_Cambio = tipoCambio
            }, tx);
        }

        /// <summary>
        /// El intercambio acredita la cuenta de efectivo; los demás conceptos, la cuenta del servicio.
        /// </summary>
        private static void RegistrarAsiento(IDbConnection conn, IDbTransaction tx, MovimientoCaja mov)
        {
            var (datos, servicio, numDoc, tipoCambio) = mov;
            var esIntercambio = servicio.Intercambio == 1;

            conn.Execute(SqlDocsAsiento, new
            {
                datos.Tipo_Documento,
                Cod_Transaccion = numDoc,
                Monto = (servicio.Mnt_Bruto ?? 0m) * Tipo_Cambio_Apl(tipoCambio),
                Movimiento = "C",
                datos.Cod_Divisa,
                Tipo_Cambio = esIntercambio ? tipoCambio : 1m,
                datos.Cod_Contabilidad,
                servicio.Cod_Unidad,
                servicio.Cod_Centro_Costo,
                Ef_Cta = esIntercambio ? servicio.Ef_Cta : servicio.Cod_Cuenta,
                Referencia_01 = datos.Cod_Recaudador,
                Referencia_02 = datos.Cod_Servicio,
                Referencia_03 = Recortar(datos.Num_Referencia, 30),
                Divisa_Rev = 0,
                No_Reversa = 0
            }, tx);
        }

        private static void RegistrarPagos(IDbConnection conn, IDbTransaction tx, MovimientoCaja mov)
        {
            var (datos, servicio, numDoc, _) = mov;

            conn.Execute(SqlDesglocePagosDocFinal, new CajasDesglocePagosDocFinalParams
            {
                Cod_Caja = datos.Cod_Caja,
                Cod_Apertura = datos.Cod_Apertura,
                Tiquete = datos.Tiquete,
                Usuario = datos.Usuario,
                Tipo_Documento = datos.Tipo_Documento,
                Cod_Transaccion = numDoc,
                Cod_Unidad = servicio.Cod_Unidad,
                Referencia_01 = datos.Cod_Recaudador,
                Referencia_02 = datos.Cod_Servicio
            }, tx);

            // Salida de efectivo del intercambio de valores.
            if (servicio.Intercambio == 1)
            {
                conn.Execute(SqlIntercambioRegistra, new CajasIntercambioRegistraParams
                {
                    Tipo_Documento = datos.Tipo_Documento,
                    Cod_Transaccion = numDoc,
                    Ef_Codigo = servicio.Ef_Codigo,
                    Monto = datos.Monto,
                    Ef_Cta = servicio.Ef_Cta,
                    Cod_Unidad = servicio.Cod_Unidad,
                    Usuario = datos.Usuario
                }, tx);
            }

            if (servicio.Valor_Transito_Valida == 1)
            {
                conn.Execute(SqlValoresTransitoRegistra, new CajasValoresTransitoRegistraParams
                {
                    Tipo_Documento = datos.Tipo_Documento,
                    Cod_Transaccion = numDoc,
                    Cod_Recaudador = datos.Cod_Recaudador,
                    Cod_Servicio = datos.Cod_Servicio,
                    Cod_Caja = datos.Cod_Caja,
                    Cod_Apertura = datos.Cod_Apertura,
                    Usuario = datos.Usuario
                }, tx);
            }
        }

        /// <summary>
        /// Comprobante electrónico y recibo digital. El movimiento ya está aplicado,
        /// por lo que un fallo aquí se informa sin anularlo.
        /// </summary>
        private void EmitirComprobantes(int codEmpresa, CajasTransaccionAplicarParams param, CajasTransaccionAplicarResult result)
        {
            var errores = new List<string>();

            var factura = DbHelper.ExecuteSingleQuery<int>(
                _portalDb,
                codEmpresa,
                "select dbo.fxCajas_Factura_Genera_Valida(@Cod_Recaudador, @Cod_Servicio)",
                0,
                new { param.Cod_Recaudador, param.Cod_Servicio });

            if (factura.Code != 0)
            {
                errores.Add($"Comprobante electrónico: {factura.Description}");
            }
            else if (factura.Result == 1)
            {
                var esTiquete = param.Tipo_Comprobante == "T";
                var emision = CajasGeneralTE_Ejecutar(codEmpresa, new CajasGeneralTEParams
                {
                    Tipo_Documento = result.Tipo_Documento,
                    Cod_Transaccion = result.Cod_Transaccion,
                    Tipo = esTiquete ? "T" : "F"
                });

                if (emision.Code != 0)
                    errores.Add($"Comprobante electrónico: {emision.Description}");
                else
                    result.Documento_Electronico = esTiquete
                        ? "Tiquete Electrónico --> Emitido!"
                        : "Factura Electrónica --> Emitida!";
            }

            if (param.Recibo_Digital == true)
            {
                var recibo = CajasReciboDigital(codEmpresa, new CajasReciboDigitalParams
                {
                    NumeroDocumento = result.Cod_Transaccion,
                    TipoDocumento = result.Tipo_Documento,
                    TipoComprobante = "General"
                });

                if (recibo.Code != 0)
                    errores.Add($"Recibo digital: {recibo.Description}");
            }

            result.Errores_Emision = string.Join(Environment.NewLine, errores);
        }

        private static string Recortar(string? valor, int largo)
        {
            var texto = valor ?? string.Empty;
            return texto.Length <= largo ? texto : texto[..largo];
        }
    }
}
