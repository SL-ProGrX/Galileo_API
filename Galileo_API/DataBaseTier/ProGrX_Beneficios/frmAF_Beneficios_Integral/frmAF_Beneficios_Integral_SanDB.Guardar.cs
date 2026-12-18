using System.Data;
using Dapper;
using Galileo.Models;
using Galileo.Models.AF;
using Galileo.Models.ERROR;

namespace Galileo.DataBaseTier.ProGrX_Beneficios
{
    public partial class FrmAfBeneficiosIntegralSanDB
    {
        /// <summary>
        /// Guarda la sanción del socio: inserta cuando sancion_id es 0, actualiza en caso contrario.
        /// </summary>
        /// <param name="CodCliente">Código de empresa/cliente.</param>
        /// <param name="sancion">Datos de la sanción.</param>
        /// <returns>Resultado de la operación. En inserto exitoso, Description trae el nuevo sancion_id.</returns>
        public ErrorDto BeneSancionesSocio_Guardar(int CodCliente, AfiBeneSancionesDto sancion)
        {
            try
            {
                if (sancion.sancion_id == 0)
                {
                    return BeneSancion_Insertar(CodCliente, sancion)
                        ? new ErrorDto { Code = 0, Description = sancion.sancion_id.ToString() }
                        : new ErrorDto { Code = -1, Description = "Error al actualizar el dato" };
                }

                return BeneSancion_Actualizar(CodCliente, sancion);
            }
            catch (Exception ex)
            {
                return new ErrorDto { Code = -1, Description = ex.Message };
            }
        }

        /// <summary>
        /// Inserta la sanción del socio mediante el SP de registro y deja traza en bitácora.
        /// </summary>
        private bool BeneSancion_Insertar(int CodCliente, AfiBeneSancionesDto sancion)
        {
            const string procedure = "[spAFI_Bene_Sancion_Registro]";
            const string sqlUltimoId = @"SELECT TOP 1 SANCION_ID FROM AFI_BENE_SANCIONES
                                          WHERE CEDULA = @cedula ORDER BY SANCION_ID DESC";

            var result = DbHelper.WithConn(CreatePortalDb(), CodCliente, connection =>
            {
                var values = new
                {
                    Cedula = sancion.cedula,
                    TipoSancion = sancion.tipo_sancion,
                    Activo = sancion.activo ? 1 : 0,
                    Notas = sancion.notas,
                    FechaInicio = sancion.fecha_inicio,
                    FechaCorte = sancion.fecha_corte,
                    Monto = sancion.monto,
                    CodigoCobro = sancion.codigo_cobro,
                    Plazo = sancion.plazo,
                    NOperacion = sancion.n_operacion,
                    RegistroUsuario = sancion.registro_usuario
                };

                connection.Execute(procedure, values, commandType: CommandType.StoredProcedure);

                sancion.sancion_id = connection.QueryFirstOrDefault<int>(
                    sqlUltimoId, new { cedula = sancion.cedula });

                RegistrarBitacora(CodCliente, sancion, "Inserta",
                    $"Inserta datos Sanción COD: [{sancion.sancion_id}]");

                return true;
            });

            return result.Code == 0 && result.Result;
        }

        /// <summary>
        /// Actualiza la sanción del socio (también sirve para activar/desactivar) y deja traza en bitácora.
        /// </summary>
        private ErrorDto BeneSancion_Actualizar(int CodCliente, AfiBeneSancionesDto sancion)
        {
            const string sqlSancion = @"
                UPDATE [dbo].[AFI_BENE_SANCIONES]
                   SET [TIPO_SANCION]     = @tipoSancion,
                       [ACTIVO]           = @activo,
                       [NOTAS]            = @notas,
                       [MONTO]            = @monto,
                       [CODIGO_COBRO]     = @codigoCobro,
                       [PLAZO]            = @plazo,
                       [MODIFICA_FECHA]   = GETDATE(),
                       [MODIFICA_USUARIO] = @registroUsuario
                 WHERE SANCION_ID = @sancionId";

            const string sqlCredito = @"
                UPDATE [dbo].[REG_CREDITOS]
                   SET PLAZO = @plazoCredito
                 WHERE id_solicitud = @nOperacion";

            var result = DbHelper.WithConn(CreatePortalDb(), CodCliente, connection =>
            {
                var detalle = ArmarDetalleActualizacion(connection, sancion);

                connection.Execute(sqlSancion, new
                {
                    tipoSancion = sancion.tipo_sancion,
                    activo = sancion.activo ? 1 : 0,
                    notas = sancion.notas,
                    monto = sancion.monto,
                    codigoCobro = sancion.codigo_cobro,
                    plazo = sancion.plazo ?? 0,
                    registroUsuario = sancion.registro_usuario,
                    sancionId = sancion.sancion_id
                });

                connection.Execute(sqlCredito, new
                {
                    plazoCredito = sancion.plazocredito,
                    nOperacion = sancion.n_operacion
                });

                RegistrarBitacora(CodCliente, sancion, "Actualiza", detalle);

                return true;
            });

            return new ErrorDto { Code = result.Code, Description = result.Description };
        }

        /// <summary>
        /// Valores previos de la sanción, usados para detallar la bitácora.
        /// </summary>
        private sealed class SancionAnterior
        {
            public string? tipo_sancion { get; set; }
            public bool activo { get; set; }
            public decimal? monto { get; set; }
            public int? plazo { get; set; }
            public string? notas { get; set; }
            public string? codigo_cobro { get; set; }
            public int? plazo_credito { get; set; }
        }

        /// <summary>
        /// Arma el detalle de bitácora indicando qué campos de la sanción cambiaron (antes → después).
        /// </summary>
        private static string ArmarDetalleActualizacion(System.Data.IDbConnection connection, AfiBeneSancionesDto sancion)
        {
            var encabezado = $"Actualiza datos Sanción COD: [{sancion.sancion_id}]";

            const string sqlAnterior = @"
                SELECT S.TIPO_SANCION AS tipo_sancion, S.ACTIVO AS activo, S.MONTO AS monto, S.PLAZO AS plazo,
                       S.NOTAS AS notas, S.CODIGO_COBRO AS codigo_cobro,
                       (SELECT R.PLAZO FROM REG_CREDITOS R WHERE R.ID_SOLICITUD = S.N_OPERACION) AS plazo_credito
                FROM AFI_BENE_SANCIONES S
                WHERE S.SANCION_ID = @sancionId";

            var anterior = connection.QueryFirstOrDefault<SancionAnterior>(sqlAnterior, new { sancionId = sancion.sancion_id });
            if (anterior is null)
            {
                return encabezado;
            }

            var cambios = new List<string>();
            AgregarCambio(cambios, "Motivo",
                DescribirMotivo(connection, anterior.tipo_sancion),
                DescribirMotivo(connection, sancion.tipo_sancion));
            AgregarCambio(cambios, "Activo", anterior.activo ? "Sí" : "No", sancion.activo ? "Sí" : "No");
            AgregarCambio(cambios, "Monto",
                (anterior.monto ?? 0).ToString("N2"),
                Convert.ToDecimal(sancion.monto ?? 0).ToString("N2"));
            AgregarCambio(cambios, "Plazo", (anterior.plazo ?? 0).ToString(), (sancion.plazo ?? 0).ToString());
            AgregarCambio(cambios, "Plazo crédito",
                (anterior.plazo_credito ?? 0).ToString(), (sancion.plazocredito ?? 0).ToString());
            AgregarCambio(cambios, "Código cobro", anterior.codigo_cobro, sancion.codigo_cobro);
            AgregarCambio(cambios, "Notas", anterior.notas, sancion.notas);

            var detalle = cambios.Count == 0
                ? $"{encabezado} | Sin cambios en los datos"
                : $"{encabezado} | {string.Join(" | ", cambios)}";

            return detalle.Length > 2000 ? detalle[..2000] : detalle;
        }

        private static void AgregarCambio(List<string> cambios, string campo, string? antes, string? despues)
        {
            var a = (antes ?? string.Empty).Trim();
            var d = (despues ?? string.Empty).Trim();
            if (a != d)
            {
                cambios.Add($"{campo}: [{a}] → [{d}]");
            }
        }

        private static string DescribirMotivo(System.Data.IDbConnection connection, string? tipo)
        {
            if (string.IsNullOrWhiteSpace(tipo))
            {
                return string.Empty;
            }

            var descripcion = connection.QueryFirstOrDefault<string>(
                "SELECT DESCRIPCION FROM AFI_BENE_SANCIONES_TIPOS WHERE TIPO_SANCION = @tipo",
                new { tipo });

            return string.IsNullOrWhiteSpace(descripcion) ? tipo : $"{tipo} - {descripcion.Trim()}";
        }

        /// <summary>
        /// Registra el movimiento de la sanción en la bitácora de beneficios (helper compartido).
        /// </summary>
        private void RegistrarBitacora(int CodCliente, AfiBeneSancionesDto sancion, string movimiento, string detalle)
        {
            _mBeneficiosDB.BitacoraBeneficios(new BitacoraBeneInsertarDto
            {
                EmpresaId = CodCliente,
                cod_beneficio = sancion.cod_beneficio ?? string.Empty,
                consec = sancion.consec ?? 0,
                movimiento = movimiento,
                detalle = detalle,
                registro_usuario = sancion.registro_usuario
            });
        }
    }
}
