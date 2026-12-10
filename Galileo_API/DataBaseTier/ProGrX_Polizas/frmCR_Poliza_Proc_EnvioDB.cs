using System.Data;
using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX_Polizas;

namespace Galileo_API.DataBaseTier.ProGrX_Polizas
{
    public partial class FrmCrPolizaProcEnvioDb
    {
        // Los SP de cierre de pólizas superan los 30 s que Dapper aplica por defecto.
        private const int CommandTimeoutSeconds = 360;

        private const string CampoPolOperacion = "POL_OPERACION";
        private const string CampoNumRetencion = "NUM_RETENCION";

        private readonly PortalDB _portalDb;

        public FrmCrPolizaProcEnvioDb(IConfiguration config)
        {
            _portalDb = new PortalDB(config);
        }

        /// <summary>
        /// Obtiene listado de pólizas para cargar combo (cboPoliza en VB6).
        /// </summary>
        public ErrorDto<List<DropDownListaGenericaModel>> Crd_PolizasProcEnvio_Catalogo_Obtener(int CodEmpresa)
        {
            return DbHelper.WithConn(_portalDb, CodEmpresa, conn =>
            {
                const string query = @"
                        SELECT
                            COD_POLIZA     AS item,
                            DESCRIPCION    AS descripcion
                        FROM CRD_CATALOGO_POLIZAS";

                return conn.Query<DropDownListaGenericaModel>(query).ToList();
            });
        }

        /// <summary>
        /// Metodo para obtener metadata de la grilla según el tipo de póliza, basado en el código de póliza seleccionado. En tu VB6 esto se hacía con un Select Case sobre el tipo obtenido desde la BD, y luego se armaba la grilla con los headers correspondientes.
        /// </summary>
        /// <param name="CodEmpresa"></param>
        /// <param name="req"></param>
        /// <returns></returns>
        public ErrorDto<CrdPolizaGridMetaResponseDto> Crd_PolizasProcEnvio_GridMeta_Obtener(int CodEmpresa, CrdPolizaGridMetaRequestDto req)
        {
            using var conn = DbHelper.OpenConnection(_portalDb, CodEmpresa);

            var response = new ErrorDto<CrdPolizaGridMetaResponseDto>();

            var codPoliza = (req.cod_poliza ?? "").Trim();
            if (string.IsNullOrWhiteSpace(codPoliza))
            {
                return DbHelper.CreateErrorResponse<CrdPolizaGridMetaResponseDto>("Debe indicar el código de la póliza.");
            }

            var tipo = conn.ExecuteScalar<string>(
                "exec spPolizas_Tipo_Aplicacion @cod_poliza",
                new { cod_poliza = codPoliza }
            ) ?? "";

            tipo = tipo.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(tipo))
                return DbHelper.CreateErrorResponse<CrdPolizaGridMetaResponseDto>("No se pudo determinar el tipo de póliza.");

            // 2) Armar columnas (VB6: Select Case rs!Tipo ... Add headers)
            var columns = BuildColumnsByTipo(tipo);

            var resp = new CrdPolizaGridMetaResponseDto
            {
                tipo = tipo,
                columns = columns
            };

            response.Result = resp;

            return response;
        }

        /// <summary>
        /// Metodo para consultar los datos de la póliza según el código y tipo, aplicando el análisis (Crédito o Retención) y fecha de corte. En tu VB6 esto se hacía con un Select Case sobre el tipo para determinar qué SP ejecutar, y luego se llenaba la grilla con los resultados.
        /// </summary>
        /// <param name="CodEmpresa"></param>
        /// <param name="req"></param>
        /// <returns></returns>
        public ErrorDto<CrdPolizaConsultaResponseDto> Crd_PolizasProcEnvio_Consultar(
            int CodEmpresa,
            CrdPolizaConsultaRequestDto req)
        {
            using var conn = DbHelper.OpenConnection(_portalDb, CodEmpresa);

            var codPoliza = (req.cod_poliza ?? "").Trim();

            if (string.IsNullOrWhiteSpace(codPoliza))
            {
                return DbHelper.CreateErrorResponse<CrdPolizaConsultaResponseDto>("Debe indicar la póliza.");
            }

            // Igual que GridMeta: ExecuteScalar. QueryFirstOrDefault<string> no mapea bien
            // el resultset del SP y dejaba tipo vacío → "Tipo de póliza no soportado: ".
            var tipo = (conn.ExecuteScalar<string>(
                    "exec spPolizas_Tipo_Aplicacion @cod_poliza",
                    new { cod_poliza = codPoliza }) ?? string.Empty)
                .Trim()
                .ToUpperInvariant();

            if (string.IsNullOrWhiteSpace(tipo))
            {
                return DbHelper.CreateErrorResponse<CrdPolizaConsultaResponseDto>(
                    "No se pudo determinar el tipo de póliza.");
            }

            string sql;
            try
            {
                sql = BuildSqlByTipo(tipo, req.analisis);
            }
            catch (Exception ex)
            {
                return DbHelper.CreateErrorResponse<CrdPolizaConsultaResponseDto>(ex.Message);
            }

            var data = conn.Query(
                sql,
                new
                {
                    Poliza = codPoliza,
                    Corte = req.fecha_corte.ToString("yyyy-MM-dd")
                },
                commandTimeout: CommandTimeoutSeconds).ToList();

            var rows = data
                .Select(r => (IDictionary<string, object>)r)
                .Select(dict => dict
                    .GroupBy(k => k.Key, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(
                        group => group.Key.ToUpperInvariant(),
                        group => (object?)group.First().Value,
                        StringComparer.OrdinalIgnoreCase
                    ))
                .ToList();

            AgregarPolOperacion(rows);
            if (tipo is "PPC" or "HVID" or "PVID" or "PINC" or "PINCC")
                CompletarNombreSocio(conn, rows);

            if (EsPrendaria(tipo))
                AgregarPolizaExterna(conn, rows);

            var columns = BuildColumnsByTipo(tipo);

            return DbHelper.CreateOkResponse(new CrdPolizaConsultaResponseDto
            {
                tipo = tipo,
                columns = columns,
                rows = rows,
                total = rows.Count
            });
        }


        /// <summary>
        /// Vida muestra ID_SOLICITUD en Referencia y Pol Operación (VB6) y en # RETENCION POLIZA (SL-431).
        /// La grilla exige un campo por columna, por eso se duplica el valor con otras llaves.
        /// </summary>
        private static void AgregarPolOperacion(List<Dictionary<string, object?>> rows)
        {
            foreach (var row in rows)
            {
                if (!row.TryGetValue("ID_SOLICITUD", out var operacion))
                    continue;

                row[CampoPolOperacion] = operacion;
                row[CampoNumRetencion] = operacion;
            }
        }

        /// <summary>
        /// Recupera los nombres de pila completos cuando el SP devuelve NOMBRE_1 truncado.
        /// Se consulta por lotes para no superar el límite de parámetros de SQL Server.
        /// </summary>
        private static void CompletarNombreSocio(
            IDbConnection conn,
            List<Dictionary<string, object?>> rows)
        {
            var cedulas = rows
                .Select(row => row.TryGetValue("CEDULA", out var valor)
                    ? Convert.ToString(valor)?.Trim()
                    : null)
                .Where(cedula => !string.IsNullOrWhiteSpace(cedula))
                .Select(cedula => cedula!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var nombres = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var lote in cedulas.Chunk(500))
            {
                const string sql = @"
                    SELECT CEDULA AS Cedula, NOMBREv2 AS Nombre
                    FROM SOCIOS
                    WHERE CEDULA IN @Cedulas";

                foreach (var socio in conn.Query<NombreSocioRow>(
                    sql, new { Cedulas = lote }, commandTimeout: CommandTimeoutSeconds)
                    .Where(socio => !string.IsNullOrWhiteSpace(socio.Cedula)))
                {
                    nombres[socio.Cedula.Trim()] = socio.Nombre?.Trim() ?? string.Empty;
                }
            }

            foreach (var row in rows)
            {
                var cedula = row.TryGetValue("CEDULA", out var valor)
                    ? Convert.ToString(valor)?.Trim() ?? string.Empty
                    : string.Empty;

                var nombreRespaldo = row.TryGetValue("NOMBRE_COMPLETO", out var completo)
                    ? Convert.ToString(completo)?.Trim() ?? string.Empty
                    : string.Empty;

                row["NOMBRE"] =
                    nombres.TryGetValue(cedula, out var nombre)
                    && !string.IsNullOrWhiteSpace(nombre)
                        ? nombre
                        : nombreRespaldo;
            }
        }

        private sealed class NombreSocioRow
        {
            public string Cedula { get; set; } = string.Empty;
            public string? Nombre { get; set; }
        }

        private static string BuildSqlByTipo(string tipo, string analisis)
        {
            bool esCredito = EsAnalisisCredito(analisis);

            return tipo switch
            {
                "PPC" => "exec spPoliza_PPC_Cierre @Poliza, @Corte",

                "HVID" or "PVID" =>
                    esCredito
                        ? "exec spPoliza_Sicama @Poliza, @Corte"
                        : "exec spPoliza_Sicama_Retencion @Poliza, @Corte",

                "PREN" =>
                    esCredito
                        ? "exec spPoliza_Prendas_Cierre @Poliza, @Corte"
                        : "exec spPoliza_Prendas_Cierre_Retencion @Poliza, @Corte",

                "PVEH" =>
                    esCredito
                        ? "exec spPoliza_Prendas_Cierre @Poliza, @Corte"
                        : "exec spPoliza_Prendas_Cierre_Retencion @Poliza, @Corte",

                "PINC" or "PINCC" =>
                    "exec spPoliza_Incendio_Cierre_Retencion @Poliza, @Corte, 0, '', 'T'",

                _ => throw new InvalidOperationException($"Tipo de póliza no soportado: {tipo}")
            };
        }

        private static bool EsAnalisisCredito(string? analisis)
            => analisis?.StartsWith("C", StringComparison.OrdinalIgnoreCase) == true;

        private static List<GridColumnDto> BuildColumnsByTipo(string tipo)
        {
            static GridColumnDto Col(string field, string title, int width, string align = GridConstants.Align.Left, string? format = null)
                => new() { field = field, title = title, width = width, align = align, format = format };

            // Las filas se devuelven con las llaves en MAYÚSCULAS (ver Crd_PolizasProcEnvio_Consultar),
            // por eso el field de cada columna también va en mayúsculas para que la grilla lo encuentre.
            static List<GridColumnDto> DedupByField(IEnumerable<GridColumnDto> cols)
                => cols
                    .GroupBy(c => c.field ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                    .Select(g =>
                    {
                        var col = g.First();
                        col.field = col.field?.ToUpperInvariant();
                        return col;
                    })
                    .ToList();

            // ============================================================
            // BLOQUES (definidos una sola vez, para que Sonar no vea copy/paste)
            // ============================================================

            // Persona (CEDULA + nombres)
            static IEnumerable<GridColumnDto> PersonaCedula()
                => new[]
                {
            Col(GridConstants.Fields.Cedula, GridConstants.Titles.Cedula, 2000),
            Col("APELLIDO_1", "Apellido 1", 2000),
            Col("APELLIDO_2", "Apellido 2", 2000),
            Col("NOMBRE", "Nombre", 4000),
                };

            static IEnumerable<GridColumnDto> Demografia(int fechaWidth, bool incluyeEdad)
                => incluyeEdad
                    ? new[]
                    {
                Col(GridConstants.Fields.Genero, GridConstants.Titles.Genero, 1000, GridConstants.Align.Center),
                Col(GridConstants.Fields.FechaNacimiento, GridConstants.Titles.FechaNacimiento, fechaWidth, GridConstants.Align.Center, GridConstants.Formats.DateYMD),
                Col("EDAD", "Edad", 1000, GridConstants.Align.Center),
                    }
                    : new[]
                    {
                Col(GridConstants.Fields.Genero, GridConstants.Titles.Genero, 1000, GridConstants.Align.Center),
                Col(GridConstants.Fields.FechaNacimiento, GridConstants.Titles.FechaNacimiento, fechaWidth, GridConstants.Align.Center, GridConstants.Formats.DateYMD),
                    };

            static IEnumerable<GridColumnDto> Contacto()
                => new[]
                {
            Col(GridConstants.Fields.Email, GridConstants.Titles.Email, 2000),
            Col(GridConstants.Fields.Telefono, GridConstants.Titles.Telefono, 2000, GridConstants.Align.Center),
                };

            static GridColumnDto CrdCodigo(string title = GridConstants.Titles.CrdCodigo)
                => Col("CREDITO_CODIGO", title, 1500, GridConstants.Align.Center);

            static GridColumnDto CrdMonto()
                => Col(GridConstants.Fields.CreditoMonto, GridConstants.Titles.CrdMonto, 1500, GridConstants.Align.Right, GridConstants.Formats.Numeric2);

            static GridColumnDto CrdSaldo()
                => Col(GridConstants.Fields.CreditoSaldo, GridConstants.Titles.CrdSaldo, 1500, GridConstants.Align.Right, GridConstants.Formats.Numeric2);

            static IEnumerable<GridColumnDto> CrdEstadoYOps()
                => new[]
                {
            Col("CREDITO_ESTADO",    GridConstants.Titles.CrdEstado,    2000, GridConstants.Align.Center),
            Col("VINCULADAS",        GridConstants.Titles.CrdOps,       2000, GridConstants.Align.Center),
                };

            static IEnumerable<GridColumnDto> PolizaBase()
            => new[]
            {
                Col("COD_POLIZA", "Pol.Código", 1100, GridConstants.Align.Center),
                Col("CODIGO", "Pol.Retención", 1100, GridConstants.Align.Center),
            };

            // Vehículo: PREN vs PVEH (parámetro mata el copy/paste)
            static IEnumerable<GridColumnDto> Vehiculo(bool incluyeMotorYChasis)
            {
                var baseVeh = new List<GridColumnDto>
                {
                    Col("USO", incluyeMotorYChasis ? "Uso del Vehículo" : "Uso", 2000),
                    Col("PLACA", "PLACA REGISTRAL", 2000),
                    Col("ID_PROVISIONAL", "PLACA PROVISIONAL", 2000),
                    Col("MARCA_DESC", "Marca", 2000),
                    Col("MODELO_DESC", "Modelo", 2000),
                    Col("PRESENTACION_DESC", "Presentación", 2000),
                    Col("ANIO", "Año Vehículo", 1000, GridConstants.Align.Center),
                };

                if (incluyeMotorYChasis)
                {
                    baseVeh.Add(Col("VIN_MOTOR", "Motor CC", 2000));
                    baseVeh.Add(Col("CHASIS_NUMERO", "Chasis", 3000));
                }

                baseVeh.Add(Col("COLOR", "Color", 2000));
                return baseVeh;
            }

            static IEnumerable<GridColumnDto> MontoYMovimiento()
                => new[]
                {
            Col("MONTO", GridConstants.Titles.MontoAsegurado, 2000, GridConstants.Align.Right, GridConstants.Formats.Numeric2),
            Col(GridConstants.Fields.Movimiento, GridConstants.Titles.Movimiento, 2000),
                };

            // PCG / PDE (Identificacion / NombreCompleto, etc.)
            static IEnumerable<GridColumnDto> PersonaIdentificacionBase()
                => new[]
                {
            Col("Identificacion", "Identificación", 2000),
            Col("NombreCompleto", "Nombre Completo", 4000),
            Col("FechaNacimiento", "Fecha Nacimiento", 2000, GridConstants.Align.Center, GridConstants.Formats.DateYMD),
            Col(GridConstants.Fields.Genero, GridConstants.Titles.Genero, 1000, GridConstants.Align.Center),
            Col(GridConstants.Fields.Nacionalidad, GridConstants.Titles.Nacionalidad, 2000),
                };

            // HVID / PVID (fields distintos)
            static IEnumerable<GridColumnDto> HvidBase()
                => new[]
                {
            Col("Cedula", "Cédula", 2000),
            Col("APELLIDO_1", "Apellido 1", 2000),
            Col("APELLIDO_2", "Apellido 2", 2000),
            Col("NOMBRE", "Nombre", 4000),

            Col("MONTO_ASEGURADO_01", GridConstants.Titles.MontoAsegurado, 2000, GridConstants.Align.Right, GridConstants.Formats.Numeric2),

            Col(GridConstants.Fields.Genero, GridConstants.Titles.Genero, 1000, GridConstants.Align.Center),
            Col(GridConstants.Fields.FechaNacimiento, GridConstants.Titles.FechaNacimiento, 2500, GridConstants.Align.Center, GridConstants.Formats.DateYMD),
            Col("EDAD", "Edad", 1000, GridConstants.Align.Center),

            Col("FECHA_EMISION", GridConstants.Titles.FechaEmision, 2000, GridConstants.Align.Center, GridConstants.Formats.DateYMD),

            Col("Movimiento", "Descripción", 2000, GridConstants.Align.Center),
            Col("MONEDA", "Moneda", 1500, GridConstants.Align.Center),

            Col("Id_Solicitud", "Referencia", 1000),

            Col("Email", GridConstants.Titles.Email, 2000),
            Col(GridConstants.Fields.Telefono, GridConstants.Titles.Telefono, 2000, GridConstants.Align.Center),

            Col("Provincia_Desc", "Provincia", 2000),
            Col("Canton_Desc", "Canton", 2000),
            Col("Distrito_Desc", "Distrito", 2000),

            Col("Nombre_Completo", GridConstants.Titles.NombreCompleto, 4000),

            CrdCodigo(GridConstants.Titles.CodLineaCredito),
            Col(CampoPolOperacion, "Pol Operación", 2000, GridConstants.Align.Center),
            CrdMonto(),
            CrdSaldo(),
                }
                .Concat(CrdEstadoYOps())
                .Concat(new[]
                {
            Col("cod_poliza", "Pol.Código", 1500, GridConstants.Align.Center),
            Col("CODIGO", "Pol.Retención", 1500, GridConstants.Align.Center),
            Col("CREDITO_OPERACION", "CRD.Operación", 2000, GridConstants.Align.Center),
                });

            // ============================================================
            // FACTORIES por tipo (cada uno sólo compone bloques)
            // ============================================================

            // Move Map declaration before its usage to fix CS0165
            Dictionary<string, Func<IEnumerable<GridColumnDto>>> Map = new(StringComparer.OrdinalIgnoreCase);

            Map["PPC"] = () =>
                PersonaCedula()
                    .Concat(Demografia(2500, incluyeEdad: true))
                    .Concat(Contacto())
                    .Concat(new[]
                    {
                Col("MONTO_ASEGURADO_01", GridConstants.Titles.MontoAsegurado, 2000, GridConstants.Align.Right, GridConstants.Formats.Numeric2),
                Col("FECHA_EMISION", GridConstants.Titles.FechaEmision, 2000, GridConstants.Align.Center, GridConstants.Formats.DateYMD),
                Col("MONEDA", "Moneda", 1500, GridConstants.Align.Center),
                Col(GridConstants.Fields.Movimiento, GridConstants.Titles.Movimiento, 2000, GridConstants.Align.Center),
                Col(GridConstants.Fields.NombreCompleto, GridConstants.Titles.NombreCompleto, 4000),
                    });

            Map["PCG"] = () =>
                PersonaIdentificacionBase()
                    .Concat(new[]
                    {
                Col(GridConstants.Fields.Movimiento, GridConstants.Titles.Movimiento, 2000, GridConstants.Align.Center)
                    });

            Map["PDE"] = () =>
                PersonaIdentificacionBase()
                    .Concat(new[]
                    {
                Col("MontoAsegurado", GridConstants.Titles.MontoAsegurado, 2000, GridConstants.Align.Right, GridConstants.Formats.Numeric2),
                Col("Movimiento", GridConstants.Titles.Movimiento, 2000, GridConstants.Align.Center)
                    });

            Map["PINC"] = () =>
                new[] { Col("Corte", "Corte", 2000) }
                    .Concat(PersonaCedula())
                    .Concat(Demografia(2000, incluyeEdad: false))
                    .Concat(new[]
                    {
                // OJO: aquí antes Telefono/Email estaban en orden contrario en algunos tipos.
                // Si quieres que el orden sea distinto, ajusta solo aquí.
                Col(GridConstants.Fields.Telefono, GridConstants.Titles.Telefono, 2000),
                Col(GridConstants.Fields.Email, GridConstants.Titles.Email, 2000),

                Col("Folio", "No. Folio", 2000),

                Col("PROVINCIA_DESC", "Provincia", 2000),
                Col("CANTON_DESC", "Cantón", 2000),
                Col("DISTRITO_DESC", "Distrito", 2000),
                Col("DIRECCION", "Dirección Completa DE LA GARANTIA", 3000),

                Col(GridConstants.Fields.CreditoMonto, "Monto del Crédito", 1800, GridConstants.Align.Right, GridConstants.Formats.Numeric2),
                Col("ValorConstruccion", "Monto de Construcción", 1800, GridConstants.Align.Right, GridConstants.Formats.Numeric2),
                Col(GridConstants.Fields.CreditoSaldo, "Saldo del Crédito", 1800, GridConstants.Align.Right, GridConstants.Formats.Numeric2),

                Col("NumeroFinca", "No. Finca", 2000),
                Col("AreaFinca", "Area Finca", 2000),
                Col("NumPlanoCatastro", "Plano Castro", 2000),

                Col(GridConstants.Fields.Movimiento, "Tipo", 2000),

                CrdCodigo(),
                Col("ID_SOLICITUD", "No. Operación", 2000),
                    })
                    .Concat(CrdEstadoYOps())
                    .Concat(new[]
                    {
                Col("COD_POLIZA", "Cod.Póliza", 1100, GridConstants.Align.Center),
                Col("CODIGO", "Cod.Retención", 1100, GridConstants.Align.Center),
                Col("CREDITO_OPERACION", "CRD.Operación", 2000, GridConstants.Align.Center),
                    });

            Map["PINCC"] = () => Map["PINC"]();

            Map["HVID"] = () => HvidBase();
            Map["PVID"] = () => Map["HVID"]();

            // PREN (equipo médico) y PVEH (vehículo).
            static IEnumerable<GridColumnDto> Prendaria(bool esVehiculo)
                => new[]
                {
                    Col(GridConstants.Fields.Cedula, GridConstants.Titles.Cedula, 2000),
                    Col(GridConstants.Fields.NombreCompleto, "Asegurado", 4000),
                }
                .Concat(Demografia(2500, incluyeEdad: false))
                .Append(Col("CREDITO_FECHA", GridConstants.Titles.FechaEmision,
                    2000, GridConstants.Align.Center, GridConstants.Formats.DateYMD))
                .Concat(Contacto())
                .Concat(Vehiculo(esVehiculo))
                .Concat(MontoYMovimiento())
                .Concat(PolizaBase())
                .Append(Col("ID_SOLICITUD", "Pol.Operación", 1100, GridConstants.Align.Center))
                .Append(Col("CREDITO_OPERACION", "CRD.Operación", 2000, GridConstants.Align.Center))
                .Append(CrdCodigo())
                .Append(CrdMonto())
                .Append(CrdSaldo())
                .Concat(CrdEstadoYOps())
                .Concat(ColumnasPolizaExterna());

            Map["PREN"] = () => Prendaria(esVehiculo: false);
            Map["PVEH"] = () => Prendaria(esVehiculo: true);

            if (!Map.TryGetValue(tipo, out var factory))
                return new List<GridColumnDto> { Col("Info", "Tipo no soportado", 3000) };

            return DedupByField(factory());
        }

    }
}
