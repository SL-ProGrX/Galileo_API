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
        public ErrorDto<CrdPolizaGridMetaResponseDto> Crd_PolizasProcEnvio_GridMeta_Obtener(int CodEmpresa,CrdPolizaGridMetaRequestDto req)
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
                sql = BuildSqlByTipo(tipo, req.analisis, codPoliza);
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
            CompletarNombreSocio(conn, rows);

            if (EsPrendaria(tipo))
                AgregarPolizaExterna(conn, rows);

            if (EsPrendaria(tipo) || tipo is "HVID" or "PVID")
                AgregarDatosRetencion(conn, rows, codPoliza);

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
        /// Vida muestra ID_SOLICITUD en Referencia y Pol Operación (VB6).
        /// La grilla exige un campo por columna, por eso se duplica el valor con otra llave.
        /// </summary>
        private static void AgregarPolOperacion(List<Dictionary<string, object?>> rows)
        {
            foreach (var row in rows)
            {
                if (row.TryGetValue("ID_SOLICITUD", out var operacion))
                    row[CampoPolOperacion] = operacion;
            }
        }

        private static string BuildSqlByTipo(string tipo, string analisis, string codPoliza)
        {
            bool esCredito = EsAnalisisCredito(analisis);

            return tipo switch
            {
                "PPC" => "exec spPoliza_PPC_Cierre @Poliza, @Corte",

                "HVID" when esCredito &&
                    string.Equals(codPoliza, "CPV1", StringComparison.OrdinalIgnoreCase) =>
                    "exec dbo.spPoliza_Sicama_Vida_Credito_Detalle @Poliza, @Corte",

                "PVID" when esCredito &&
                    string.Equals(codPoliza, "PPCV", StringComparison.OrdinalIgnoreCase) =>
                    "exec dbo.spPoliza_Sicama_Vida_Credito_Detalle @Poliza, @Corte",

                "HVID" or "PVID" => esCredito
                    ? "exec spPoliza_Sicama @Poliza, @Corte"
                    : "exec spPoliza_Sicama_Retencion @Poliza, @Corte",

                "PREN" or "PVEH" => esCredito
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
            Col("NOMBRE_1", "Nombre 1", 2000),
            Col("NOMBRE_2", "Nombre 2", 2000),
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
            ColumnaRetencionPoliza(),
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
                    baseVeh.Add(Col("VIN_MOTOR", "VIN", 2000));
                    baseVeh.Add(Col("CILINDRAJE", "Cilindraje (CC)", 2000, GridConstants.Align.Right, GridConstants.Formats.Numeric2));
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
            Col("NOMBRE_1", "Nombre 1", 2000),
            Col("NOMBRE_2", "Nombre 2", 2000),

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
            Col("CREDITO_OPERACION", "# Operación", 2000, GridConstants.Align.Center),
            CrdMonto(),
            CrdSaldo(),
                }
                .Concat(CrdEstadoYOps())
                .Concat(new[]
                {
            Col("cod_poliza", "Pol.Código", 1500, GridConstants.Align.Center),
            ColumnaRetencionPoliza(),
                })
                .Concat(ColumnasRetencion())
                .Concat(ColumnasPolizaExterna());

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

                Col("PROVINCIA_DESC", "Provincia de la garantía", 2000),
                Col("CANTON_DESC", "Cantón de la garantía", 2000),
                Col("DISTRITO_DESC", "Distrito de la garantía", 2000),
                Col("DIRECCION", "Dirección de la garantía", 3000),

                Col("PROVINCIA_ASOCIADO_DESC", "Provincia del asociado", 2000),
                Col("CANTON_ASOCIADO_DESC", "Cantón del asociado", 2000),
                Col("DISTRITO_ASOCIADO_DESC", "Distrito del asociado", 2000),
                Col("DIRECCION_PERSONA", "Dirección del asociado", 3000),

                Col(GridConstants.Fields.CreditoMonto, "Monto del Crédito", 1800, GridConstants.Align.Right, GridConstants.Formats.Numeric2),
                Col("ValorConstruccion", "Monto de Construcción", 1800, GridConstants.Align.Right, GridConstants.Formats.Numeric2),
                Col(GridConstants.Fields.CreditoSaldo, "Saldo del Crédito", 1800, GridConstants.Align.Right, GridConstants.Formats.Numeric2),

                Col("NumeroFinca", "No. Finca", 2000),
                Col("AreaFinca", "Area Finca", 2000),
                Col("NumPlanoCatastro", "Plano Castro", 2000),
                Col("LATITUD", "Latitud", 1800, GridConstants.Align.Right),
                Col("LONGITUD", "Longitud", 1800, GridConstants.Align.Right),

                Col(GridConstants.Fields.Movimiento, "Tipo", 2000),

                CrdCodigo(),
                Col("CREDITO_OPERACION", "No. Operación", 2000),
                    })
                    .Concat(CrdEstadoYOps())
                    .Concat(new[]
                    {
                Col("COD_POLIZA", "Cod.Póliza", 1100, GridConstants.Align.Center),
                Col("CODIGO", "Cod.Retención", 1100, GridConstants.Align.Center),
                Col("ID_SOLICITUD", GridConstants.Titles.CrdOperacion, 2000, GridConstants.Align.Center),
                Col("CUOTA", GridConstants.Titles.CuotaRetencion, 1800, GridConstants.Align.Right, GridConstants.Formats.Numeric2),
                Col("ESTADO", GridConstants.Titles.EstadoRetencion, 1800, GridConstants.Align.Center),
                    })
                    .Append(ColumnaDuenoRegistral())
                    .Concat(ColumnasPolizaExterna());

            Map["PINCC"] = () => Map["PINC"]();

            Map["HVID"] = () => HvidBase();
            Map["PVID"] = () => Map["HVID"]();

            // PREN (equipo médico) y PVEH (vehículo) comparten composición.
            static IEnumerable<GridColumnDto> Prendaria(bool esVehiculo)
                => PersonaCedula()
                    .Append(Col(GridConstants.Fields.NombreCompleto, "Asegurado", 4000))
                    .Concat(Demografia(2500, incluyeEdad: false))
                    .Append(Col("CREDITO_FECHA", GridConstants.Titles.FechaEmision, 2000, GridConstants.Align.Center, GridConstants.Formats.DateYMD))
                    .Append(ColumnaSinOrigen("FECHA_VENCIMIENTO", GridConstants.Titles.FechaVencimiento))
                    .Concat(Contacto())
                    .Concat(Vehiculo(esVehiculo))
                    .Concat(MontoYMovimiento())
                    .Append(CrdCodigo(GridConstants.Titles.CodLineaCredito))
                    .Append(Col("CREDITO_OPERACION", "# OP CREDITO", 2000, GridConstants.Align.Center))
                    .Concat(PolizaBase())
                    .Concat(ColumnasRetencion())
                    .Append(CrdMonto())
                    .Append(CrdSaldo())
                    .Concat(CrdEstadoYOps())
                    .Append(ColumnaDuenoRegistral())
                    .Concat(ColumnasPolizaExterna());

            Map["PREN"] = () =>
                {
                    const string centro = GridConstants.Align.Center;
                    const string derecha = GridConstants.Align.Right;
                    const string fecha = GridConstants.Formats.DateYMD;
                    const string monto = GridConstants.Formats.Numeric2;

                    return PersonaCedula()
                        .Concat(new[]
                        {
                    Col(GridConstants.Fields.NombreCompleto, "Asegurado", 4000),
                    Col(GridConstants.Fields.Genero, "Genero", 1000, centro),
                    Col(GridConstants.Fields.FechaNacimiento, "Fecha Nac.", 2500, centro, fecha),
                    Col("CREDITO_FECHA", "Fecha Emisión", 2000, centro, fecha),
                    ColumnaSinOrigen("FECHA_VENCIMIENTO", "Fecha De Vencimiento"),
                            })
                            .Concat(Contacto())
                            .Concat(new[]
                            {
                    Col("ID_PRINCIPAL", "Id Director", 2000),
                    Col("ID_PROVISIONAL", "Id Secundario", 2000),
                    Col("COLOR", "Color", 2000),
                    Col("ANIO", "Año Fabricación", 1600, centro),
                    Col("MARCA_DESC", "Marca", 2000),
                    Col("MODELO_DESC", "Modelo", 2000),
                    Col("SERIE", "Serie", 2000),
                    Col("TIPO_PRENDA_DESC", "Tipo", 3000),
                    Col("USO", "Descripción", 3000),
                    Col("ANOTACIONES_AVALUO", "Anotaciones Avalúo", 3000),
                    Col("DUENO_REGISTRAL_NOMBRE", "Dueño Registral (Avalúo)", 3000),
                    Col("AVALUO_OBSERVACION", "Observaciones Avalúo", 3000),
                    Col("MONTO_ASEGURADO_01", "Monto Asegurado", 2000, derecha, monto),
                    Col(GridConstants.Fields.Movimiento, "Movimiento", 2000),
                    CrdCodigo("Cod Línea Crédito"),
                    Col(CampoCreditoOperacion, "# Op Crédito", 2000, centro),
                    Col("COD_POLIZA", "Pol. Código", 1500, centro),
                    Col(CampoNumRetencion, "# Retención Póliza", 2000, centro),
                    Col(CampoCuotaRetencion, "Cuota Retención", 1800, derecha, monto),
                    Col(CampoEstadoRetencion, "Estado Retención", 1800, centro),
                    Col(GridConstants.Fields.CreditoMonto, "CRD. Monto", 1500, derecha, monto),
                    Col(GridConstants.Fields.CreditoSaldo, "CRD. Saldo", 1500, derecha, monto),
                    Col("CREDITO_ESTADO", "CRD. Estado", 2000, centro),
                    Col("VINCULADAS", "CRD. Ops", 2000, centro),
                    Col("EXT_NOMBRE", "Nombre", 2000),
                    Col("EXT_CEDULA", "Cedula", 2000),
                    Col("EXT_FECHA_NACIMIENTO", "Fecha Nacimiento", 2000, centro, fecha),
                    Col("EXT_SEXO", "Sexo", 2000),
                    Col("EXT_CORREO", "Correo", 2000),
                    Col("EXT_TELEFONO", "Teléfono", 2000),
                    Col("EXT_PARENTESCO", "Parentesco", 2000),
                    Col("EXT_NUMERO_POLIZA", "# De Póliza", 2000),
                    Col("EXT_PRIMA", "Prima", 2000, derecha, monto),
                    Col("EXT_ASEGURADORA", "Aseguradora", 2000),
                    Col("EXT_FECHA_INICIO", "Fecha De Inicio", 2000, centro, fecha),
                    Col("EXT_FECHA_VENCIMIENTO", "Fecha De Vencimiento", 2000, centro, fecha),
                    Col("EXT_DETALLE_COBERTURA", "Detalle Cobertura", 2000),
                    Col("EXT_OBSERVACIONES", "Observaciones", 2000),
                            });
                };
            Map["PVEH"] = () => Prendaria(esVehiculo: true);

            if (!Map.TryGetValue(tipo, out var factory))
                return new List<GridColumnDto> { Col("Info", "Tipo no soportado", 3000) };

            return DedupByField(factory());
        }

    }
}
