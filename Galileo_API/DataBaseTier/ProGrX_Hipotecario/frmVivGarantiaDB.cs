using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo.Models.Security;
using Galileo_API.Models.ProGrX_Hipotecario;
using System.Data;

namespace Galileo_API.DataBaseTier.ProGrX_Hipotecario
{
    public class FrmVivGarantiaDB
    {
        private readonly PortalDB _portalDb;
        private readonly ClsConsultarBD _clsConsultar;
        private readonly MSecurityMainDb _bitacora;
        private readonly MHipotecarioDB _mHipotecario;
        private const int vModulo = 3;

        public FrmVivGarantiaDB(IConfiguration confi)
        {
            _portalDb = new PortalDB(confi);
            _mHipotecario = new MHipotecarioDB(confi);
            _clsConsultar = new ClsConsultarBD(confi);
            _bitacora = new MSecurityMainDb(confi);
        }

        #region Principal

        /// <summary>
        /// Obtiene la información principal de la operación según número de operación o expediente.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="request"></param>
        /// <returns></returns>
        public ErrorDto<FrmVivGarantiaOperacionResponse?> Viv_GarantiaOperacion_Obtener(
            int codEmpresa,
            FrmVivGarantiaCargaRequest request)
        {
            string query;

            if (request.operacion > 0)
            {
                query = @"
SELECT
    RTRIM(S.CEDULA) AS cedula,
    RTRIM(S.NOMBRE) AS nombre,
    R.ID_SOLICITUD AS id_solicitud,
    RTRIM(R.CODIGO) AS codigo,
    RTRIM(C.DESCRIPCION) AS desc_linea,
    RTRIM(ISNULL(P.COD_PREANALISIS, '')) AS expediente,
    RTRIM(R.ESTADOSOL) AS estadosol
FROM REG_CREDITOS R
INNER JOIN SOCIOS S
    ON R.CEDULA = S.CEDULA
INNER JOIN CATALOGO C
    ON R.CODIGO = C.CODIGO
LEFT JOIN CRD_PREA_PREANALISIS P
    ON R.ID_SOLICITUD = P.ID_SOLICITUD
WHERE R.ID_SOLICITUD = @operacion;";
            }
            else
            {
                query = @"
SELECT
    RTRIM(S.CEDULA) AS cedula,
    RTRIM(S.NOMBRE) AS nombre,
    P.ID_SOLICITUD AS id_solicitud,
    RTRIM(P.COD_LINEA) AS codigo,
    RTRIM(C.DESCRIPCION) AS desc_linea,
    RTRIM(ISNULL(P.COD_PREANALISIS, '')) AS expediente,
    RTRIM(ISNULL(R.ESTADOSOL, 'P')) AS estadosol
FROM CRD_PREA_PREANALISIS P
INNER JOIN SOCIOS S
    ON P.CEDULA = S.CEDULA
INNER JOIN CATALOGO C
    ON P.COD_LINEA = C.CODIGO
LEFT JOIN REG_CREDITOS R
    ON P.ID_SOLICITUD = R.ID_SOLICITUD
WHERE P.COD_PREANALISIS = @expediente;";
            }

            return DbHelper.ExecuteSingleQuery(
                _portalDb,
                codEmpresa,
                query,
                new FrmVivGarantiaOperacionResponse(),
                new
                {
                    operacion = request.operacion,
                    expediente = request.expediente.Trim()
                }
            );
        }

        /// <summary>
        /// Obtiene la cantidad de garantías registradas para una operación.
        /// Replica fxTraerNumGarantiasOperacion de VB6.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="operacion">Número de operación.</param>
        /// <returns>Cantidad de garantías.</returns>
        public ErrorDto<int> Viv_GarantiaCantidadGarantias_Obtener(
            int codEmpresa,
            long operacion)
        {
            const string query = @"
SELECT
    COUNT(1) AS cantidad
FROM ViviendaGarantia
WHERE NumeroOperacion = @operacion;";

            return DbHelper.ExecuteSingleQuery(
                _portalDb,
                codEmpresa,
                query,
                0,
                new
                {
                    operacion
                }
            );
        }

        /// <summary>
        /// Obtiene el catálogo de provincias para la garantía.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <returns></returns>
        public ErrorDto<List<DropDownListaGenericaModel>> Viv_GarantiaProvincias_Obtener(int codEmpresa)
        {
            const string query = @"
SELECT
    Provincia AS item,
    RTRIM(Descripcion) AS descripcion
FROM Provincias
ORDER BY Descripcion;";

            return DbHelper.ExecuteListQuery<DropDownListaGenericaModel>(
                _portalDb,
                codEmpresa,
                query
            );
        }

        /// <summary>
        /// Obtiene el catálogo de zonas para la garantía.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <returns></returns>
        public ErrorDto<List<DropDownListaGenericaModel>> Viv_GarantiaZonas_Obtener(int codEmpresa)
        {
            const string query = @"
SELECT
    IdZona AS item,
    RTRIM(Descripcion) AS descripcion
FROM ViviendaZonas
ORDER BY Descripcion;";

            return DbHelper.ExecuteListQuery<DropDownListaGenericaModel>(
                _portalDb,
                codEmpresa,
                query
            );
        }


        /// <summary>
        /// Obtiene el estado de una operación para validar si permite movimientos.
        /// Replica la validación fxEstadoOperacion usada por VB6.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="numeroOperacion">Número de operación.</param>
        /// <returns>Estado de la operación.</returns>
        public ErrorDto<string?> Viv_GarantiaEstadoOperacion_Obtener(
            int codEmpresa,
            long numeroOperacion)
        {
            const string query = @"
SELECT TOP 1
    RTRIM(ISNULL(R.ESTADOSOL, '')) AS estado
FROM REG_CREDITOS AS R
WHERE R.ID_SOLICITUD = @numero_operacion;";

            return DbHelper.ExecuteSingleQuery(
                _portalDb,
                codEmpresa,
                query,
                string.Empty,
                new
                {
                    numero_operacion = numeroOperacion
                }
            );
        }

        /// <summary>
        /// Valida si el cambio de grado hipotecario permite continuar según detalle de acreedores.
        /// Replica fxValidaDetalleGarantia de VB6.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="idGarantia">Id de garantía.</param>
        /// <param name="gradoHipoteca">Nuevo grado hipotecario.</param>
        /// <returns>True si permite guardar.</returns>
        public ErrorDto<bool> Viv_GarantiaDetalleGrado_Validar(
            int codEmpresa,
            long idGarantia,
            string gradoHipoteca)
        {
            string query = string.Empty;

            if (gradoHipoteca == "P")
            {
                query = @"
SELECT
    CASE WHEN COUNT(1) > 0 THEN CAST(0 AS bit) ELSE CAST(1 AS bit) END AS permite
FROM ViviendaGarantiaDetalle
WHERE IdGarantia = @id_garantia;";
            }

            if (gradoHipoteca == "S")
            {
                query = @"
SELECT
    CASE WHEN COUNT(1) > 0 THEN CAST(0 AS bit) ELSE CAST(1 AS bit) END AS permite
FROM ViviendaGarantiaDetalle
WHERE IdGarantia = @id_garantia
  AND GradoHipoteca IN ('S', 'T');";
            }

            if (string.IsNullOrWhiteSpace(query))
            {
                return new ErrorDto<bool>
                {
                    Code = 0,
                    Description = string.Empty,
                    Result = true
                };
            }

            return DbHelper.ExecuteSingleQuery(
                _portalDb,
                codEmpresa,
                query,
                true,
                new
                {
                    id_garantia = idGarantia
                }
            );
        }

        /// <summary>
        /// Guarda o modifica una garantía hipotecaria.
        /// Replica ObjAgregar.fxViviendaGarantia usando spCRDVivGarantia_A.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="request">Datos de la garantía.</param>
        /// <returns>Id de garantía generado o actualizado.</returns>
        public ErrorDto<FrmVivGarantiaGuardarResponse> Viv_GarantiaGuardar(
            int codEmpresa,
            FrmVivGarantiaGuardarRequest request)
        {
            return DbHelper.WithConn(_portalDb, codEmpresa, conn =>
            {
                var parametros = new DynamicParameters();

                // VB6 usa -1 para una garantía nueva; el SP solo inserta con @IdGarantia = -1
                int idGarantiaSp = request.id_garantia > 0 ? (int)request.id_garantia : -1;
                parametros.Add("@IdGarantia", idGarantiaSp, DbType.Int32, ParameterDirection.InputOutput);
                parametros.Add("@IdZona", request.id_zona, DbType.Int32);
                parametros.Add("@UbicacionProvincia", request.ubicacion_provincia.Trim(), DbType.String);
                parametros.Add("@UbicacionCanton", request.ubicacion_canton.Trim(), DbType.String);
                parametros.Add("@UbicacionDistrito", TextoONulo(request.ubicacion_distrito), DbType.String);
                parametros.Add("@NumeroOperacion", request.numero_operacion.ToString(), DbType.String);
                parametros.Add("@NumeroFinca", request.numero_finca.Trim(), DbType.String);
                parametros.Add("@TipoDerecho", request.tipo_derecho.Trim(), DbType.String);
                parametros.Add("@NumPlanoCatastro", request.num_plano_catastro.Trim(), DbType.String);
                parametros.Add("@GradoHipoteca", request.grado_hipoteca.Trim(), DbType.String);
                parametros.Add("@AreaFinca", request.area_finca.ToString(), DbType.String);
                parametros.Add("@Estado", "S", DbType.String);
                parametros.Add("@Direccion", TextoONulo(request.direccion), DbType.String);
                parametros.Add("@AnotacionesFinca", TextoONulo(request.anotaciones_finca), DbType.String);
                parametros.Add("@Gravamenes", TextoONulo(request.gravamenes), DbType.String);
                parametros.Add("@AnotacionesGravamen", TextoONulo(request.anotaciones_gravamen), DbType.String);
                parametros.Add("@ObservacionAvaluo", null, DbType.String);
                parametros.Add("@RegistroUsuario", request.registro_usuario.Trim(), DbType.String);
                parametros.Add("@RegistroFecha", null, DbType.String);
                parametros.Add("@CoberturaPrimerGrado", BoolSmallInt(request.cobertura_primer_grado), DbType.Int16);
                parametros.Add("@RegistraCalAvaluo", BoolSmallInt(request.registrar_calculo_avaluo), DbType.Int16);
                parametros.Add("@RegistraCalHonorarios", BoolSmallInt(request.registrar_calculo_honorarios), DbType.Int16);
                parametros.Add("@RegistraCalHonorariosDT", BoolSmallInt(request.registrar_detalle_manual), DbType.Int16);
                parametros.Add("@Tipo_Poliza", request.tipo_poliza.Trim(), DbType.String);
                parametros.Add("@CodPreanalisis", request.expediente.Trim(), DbType.String);

                conn.Open();
                using var transaccion = conn.BeginTransaction();
                long idGarantia = conn.QueryFirstOrDefault<long>(
                    "dbo.spCRDVivGarantia_A",
                    parametros,
                    transaction: transaccion,
                    commandType: CommandType.StoredProcedure
                );

                if (idGarantia <= 0)
                {
                    idGarantia = parametros.Get<int>("@IdGarantia");
                }

                if (idGarantia <= 0)
                {
                    throw new InvalidOperationException("No se obtuvo el identificador de la garantía.");
                }

                GuardarPropiedad(conn, transaccion, idGarantia, request);
                transaccion.Commit();

                RegistrarBitacora(
                    codEmpresa,
                    request.registro_usuario,
                    request.id_garantia > 0 ? "MODIFICA - WEB" : "REGISTRA - WEB",
                    $"Garantía Hipotecaria Id: {idGarantia}, Operación: {request.numero_operacion}, Finca: {request.numero_finca.Trim()}"
                );

                return new FrmVivGarantiaGuardarResponse
                {
                    id_garantia = idGarantia
                };
            });
        }


        #endregion

        #region General

        /// <summary>
        /// Obtiene el listado general de garantías según número de operación o expediente.
        /// </summary>
        /// <param name="codEmpresa"></param>
        /// <param name="request"></param>
        /// <returns></returns>
        public ErrorDto<List<FrmVivGarantiaGeneralItem>> Viv_GarantiaGeneral_Listar(
            int codEmpresa,
            FrmVivGarantiaCargaRequest request)
        {
           var general = _clsConsultar.Viv_GarantiaTraerGarantiasxOperacion(codEmpresa, request);

            if (general.Code != 0 || general.Result is null)
            {
                return new ErrorDto<List<FrmVivGarantiaGeneralItem>>
                {
                    Code = general.Code,
                    Description = general.Description,
                    Result = []
                };
            }

            //mapeo los datos a la respuesta
            var result = new ErrorDto<List<FrmVivGarantiaGeneralItem>>
            {
                Result = general.Result.Select(g => new FrmVivGarantiaGeneralItem
                {
                    id_garantia = g.id_garantia,
                    numero_finca = g.numero_finca,
                    num_plano_catastro = g.num_plano_catastro,
                    tipo_derecho = g.tipo_derecho,
                    desc_grado_hipoteca = g.desc_grado_hipoteca,
                    area_finca = g.area_finca,
                    registro_usuario = g.registro_usuario,
                    registro_fecha = g.registro_fecha
                }).ToList()
            };

            return result;
        }

        #endregion

        #region Garantia

        /// <summary>
        /// Obtiene el detalle de una garantía por id.
        /// Replica la carga usada por sbTraerGarantia / sbLigarDatosGarantia.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="request">Id de la garantía.</param>
        /// <returns>Detalle de la garantía.</returns>
        public ErrorDto<FrmVivGarantiaDetalleResponse?> Viv_GarantiaDetalle_Obtener(
            int codEmpresa,
            FrmVivGarantiaDetalleRequest request)
        {
            if (request.id_garantia <= 0)
            {
                return new ErrorDto<FrmVivGarantiaDetalleResponse?>
                {
                    Code = -1,
                    Description = "Debe indicar una garantía válida.",
                    Result = new FrmVivGarantiaDetalleResponse()
                };
            }

            const string query = @"
                    SELECT
                        VGarantia.IdGarantia AS id_garantia,
                        ISNULL(VGarantia.NumeroOperacion, 0) AS numero_operacion,
                        RTRIM(ISNULL(VGarantia.COD_PREANALISIS, '')) AS expediente,
                        RTRIM(ISNULL(VGarantia.NumeroFinca, '')) AS numero_finca,
                        RTRIM(ISNULL(VGarantia.TipoDerecho, '')) AS tipo_derecho,
                        RTRIM(ISNULL(VGarantia.NumPlanoCatastro, '')) AS num_plano_catastro,
                        ISNULL(VGarantia.AreaFinca, 0) AS area_finca,
                        VGarantia.Latitud AS latitud,
                        VGarantia.Longitud AS longitud,
                        VGarantia.AnioConstruccion AS anio_construccion,
                        VGarantia.BienAsegurado AS bien_asegurado,
                        VGarantia.CasaEsquinera AS casa_esquinera,
                        VGarantia.NumeroPlantas AS numero_plantas,
                        VGarantia.MaterialConstruccion AS material_construccion,
                        VGarantia.Naturaleza AS naturaleza,
                        VGarantia.LinderoNorte AS lindero_norte,
                        VGarantia.LinderoSur AS lindero_sur,
                        VGarantia.LinderoEste AS lindero_este,
                        VGarantia.LinderoOeste AS lindero_oeste,
                        VGarantia.LinderoNoroeste AS lindero_noroeste,
                        VGarantia.LinderoSuroeste AS lindero_suroeste,
                        VGarantia.LinderoSureste AS lindero_sureste,
                        VGarantia.LinderoNoreste AS lindero_noreste,
                        RTRIM(ISNULL(VGarantia.GradoHipoteca, '')) AS grado_hipoteca,

                        VGarantia.UbicacionProvincia AS ubicacion_provincia,
                        VGarantia.UbicacionCanton AS ubicacion_canton,
                        VGarantia.UbicacionDistrito AS ubicacion_distrito,
                        VGarantia.IdZona AS id_zona,
                        RTRIM(ISNULL(VGarantia.Direccion, '')) AS direccion,

                        RTRIM(ISNULL(VGarantia.Tipo_Poliza, '')) AS tipo_poliza,
                        RTRIM(ISNULL(VGarantia.AnotacionesFinca, '')) AS anotaciones_finca,
                        RTRIM(ISNULL(VGarantia.Gravamenes, '')) AS gravamenes,
                        RTRIM(ISNULL(VGarantia.AnotacionesGravamen, '')) AS anotaciones_gravamen,
                        RTRIM(ISNULL(VGarantia.ObservacionAvaluo, '')) AS observacion_avaluo,

                        CAST(ISNULL(VGarantia.CoberturaPrimerGrado, 0) AS bit) AS cobertura_primer_grado,
                        CAST(ISNULL(VGarantia.RegistraCalAvaluo, 0) AS bit) AS registrar_calculo_avaluo,
                        CAST(ISNULL(VGarantia.RegistraCalHonorarios, 0) AS bit) AS registrar_calculo_honorarios,
                        CAST(ISNULL(VGarantia.RegistraCalHonorariosDT, 0) AS bit) AS registrar_detalle_manual,

                        CAST(NULL AS datetime) AS fecha_inspeccion,
                        CAST(0 AS decimal(18, 2)) AS viaticos,
                        ISNULL(VGarantia.ValorTerreno, 0) AS valor_terreno,
                        CAST(0 AS decimal(18, 2)) AS valor_construccion,
                        ISNULL(VGarantia.ValorTerreno, 0) AS valor_total_inmueble,

                        CAST('' AS varchar(250)) AS ingeniero_nombre,
                        CAST('' AS varchar(250)) AS abogado_nombre,
                        CAST('' AS varchar(1)) AS tipo_poliza_avaluo,

                        ISNULL(VGarantia.MontoNoGravable, 0) AS monto_no_gravable,
                        RTRIM(ISNULL(VGarantia.Estado, '')) AS estado,
                        CAST(CASE WHEN VGarantia.ValorTerreno IS NULL THEN 0 ELSE 1 END AS bit) AS tiene_valor_terreno
                    FROM DISTRITOS AS D
                    RIGHT JOIN ViviendaGarantia AS VGarantia
                        INNER JOIN CANTONES AS C
                            INNER JOIN PROVINCIAS AS P
                                ON C.PROVINCIA = P.PROVINCIA
                            ON VGarantia.UbicacionProvincia = C.PROVINCIA
                            AND VGarantia.UbicacionCanton = C.CANTON
                        ON D.DISTRITO = VGarantia.UbicacionDistrito
                        AND D.CANTON = VGarantia.UbicacionCanton
                        AND D.PROVINCIA = VGarantia.UbicacionProvincia
                    LEFT JOIN ViviendaZonas AS vZonas
                        ON VGarantia.IdZona = vZonas.IdZona
                    WHERE VGarantia.IdGarantia = @id_garantia;";

            return DbHelper.ExecuteSingleQuery(
                _portalDb,
                codEmpresa,
                query,
                new FrmVivGarantiaDetalleResponse(),
                new
                {
                    id_garantia = request.id_garantia
                }
            );
        }

        /// <summary>
        /// Obtiene los cantones de una provincia.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="provincia">C&#243;digo de provincia utilizado para filtrar los resultados.</param>
        /// <returns>Listado de cantones.</returns>
        public ErrorDto<List<DropDownListaGenericaModel>> Viv_GarantiaCantones_Obtener(
            int codEmpresa,
            string provincia)
        {
            const string query = @"
SELECT
    CANTON AS item,
    RTRIM(DESCRIPCION) AS descripcion
FROM CANTONES
WHERE PROVINCIA = @provincia
ORDER BY DESCRIPCION;";

            return DbHelper.ExecuteListQuery<DropDownListaGenericaModel>(
                _portalDb,
                codEmpresa,
                query,
                new
                {
                    provincia = provincia
                }
            );
        }


        /// <summary>
        /// Obtiene los distritos de una provincia y cantón.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="provincia">C&#243;digo de provincia utilizado para filtrar los resultados.</param>
        /// <param name="canton">C&#243;digo de cant&#243;n utilizado para filtrar los resultados.</param>
        /// <returns>Listado de distritos.</returns>
        public ErrorDto<List<DropDownListaGenericaModel>> Viv_GarantiaDistritos_Obtener(
            int codEmpresa,
            string provincia,
            string canton)
        {
            const string query = @"
SELECT
    DISTRITO AS item,
    RTRIM(DESCRIPCION) AS descripcion
FROM DISTRITOS
WHERE PROVINCIA = @provincia
  AND CANTON = @canton
ORDER BY DESCRIPCION;";

            return DbHelper.ExecuteListQuery<DropDownListaGenericaModel>(
                _portalDb,
                codEmpresa,
                query,
                new
                {
                    provincia = provincia,
                    canton = canton
                }
            );
        }

        /// <summary>
        /// Busca profesionales de vivienda para frmBusquedas.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="request">Filtro, tipo profesional y paginación.</param>
        /// <returns>Lista paginada de profesionales.</returns>
        public ErrorDto<List<FrmVivGarantiaProfesionalItem>> Viv_GarantiaProfesionales_Buscar(
            int codEmpresa,
            FrmVivGarantiaProfesionalesBuscarRequest request)
        {
            const string query = @"
                    SELECT
                        IdContacto AS id_contacto,
                        RTRIM(ISNULL(Identificacion, '')) AS identificacion,
                        RTRIM(ISNULL(Nombre, '')) AS nombre,
                        COUNT(1) OVER() AS total
                    FROM ViviendaContactos
                    WHERE TipoProfesional = @tipo_profesional
                      AND Estado = 'A'
                      AND (@excluir_contacto IS NULL OR IdContacto <> @excluir_contacto)
                      AND (
                            @filtro = ''
                            OR CONVERT(VARCHAR(30), IdContacto) LIKE '%' + @filtro + '%'
                            OR Identificacion LIKE '%' + @filtro + '%'
                            OR Nombre LIKE '%' + @filtro + '%'
                          )
                    ORDER BY Nombre, IdContacto
                    OFFSET @first ROWS
                    FETCH NEXT @rows ROWS ONLY;";

            return DbHelper.ExecuteListQuery<FrmVivGarantiaProfesionalItem>(
                _portalDb,
                codEmpresa,
                query,
                new
                {
                    filtro = request.filtro.Trim(),
                    tipo_profesional = request.tipo_profesional.Trim(),
                    request.excluir_contacto,
                    first = request.first,
                    rows = request.rows <= 0 ? 30 : request.rows
                }
            );
        }

        #endregion

        #region Derechos

        /// <summary>
        /// Obtiene la lista de dueños registrados para una garantía.
        /// Replica la consulta VB6 fxTraerListaDuenosxGarantia.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="request">Id de garantía.</param>
        /// <returns>Lista de dueños de la garantía.</returns>
        public ErrorDto<List<FrmVivGarantiaDerechoDuenoItem>> Viv_GarantiaDerechos_Listar(
            int codEmpresa,
            FrmVivGarantiaIdGarantiaRequest request)
        {
            const string query = @"
                SELECT
                    VDG.IdGarantia AS id_garantia,
                    RTRIM(ISNULL(VDG.Cedula, '')) AS cedula,
                    RTRIM(ISNULL(VDG.Nombre, '')) AS nombre,
                    VDG.PROVINCIA AS provincia_id,
                    VDG.CANTON AS canton_id,
                    VDG.DISTRITO AS distrito_id,
                    RTRIM(ISNULL(VDG.Direccion, '')) AS direccion,
                    RTRIM(ISNULL(P.DESCRIPCION, '')) AS desc_provincia,
                    RTRIM(ISNULL(C.DESCRIPCION, '')) AS desc_canton,
                    RTRIM(ISNULL(D.DESCRIPCION, '')) AS desc_distrito,
                    RTRIM(ISNULL(VDG.RegistroUsuario, '')) AS registro_usuario,
                    VDG.RegistroFecha AS registro_fecha
                FROM ViviendaDerechosGarantia AS VDG
                LEFT JOIN PROVINCIAS AS P
                    ON P.PROVINCIA = VDG.PROVINCIA
                LEFT JOIN CANTONES AS C
                    ON C.PROVINCIA = VDG.PROVINCIA
                    AND C.CANTON = VDG.CANTON
                LEFT JOIN DISTRITOS AS D
                    ON D.PROVINCIA = VDG.PROVINCIA
                    AND D.CANTON = VDG.CANTON
                    AND D.DISTRITO = VDG.DISTRITO
                WHERE VDG.IdGarantia = @id_garantia
                ORDER BY VDG.Cedula;";


            return DbHelper.ExecuteListQuery<FrmVivGarantiaDerechoDuenoItem>(
                _portalDb,
                codEmpresa,
                query,
                new
                {
                    id_garantia = request.id_garantia
                }
            );
        }

        /// <summary>
        /// Obtiene el nombre de un socio por cédula.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="request">Cédula del socio.</param>
        /// <returns>Datos básicos del socio.</returns>
        public ErrorDto<FrmVivGarantiaSocioItem?> Viv_GarantiaSocio_Obtener(
            int codEmpresa,
            FrmVivGarantiaSocioRequest request)
        {
            const string query = @"
SELECT
    RTRIM(ISNULL(Cedula, '')) AS cedula,
    RTRIM(ISNULL(Nombre, '')) AS nombre
FROM Socios
WHERE Cedula = @cedula;";

            return DbHelper.ExecuteSingleQuery(
                _portalDb,
                codEmpresa,
                query,
                new FrmVivGarantiaSocioItem(),
                new
                {
                    cedula = request.cedula.Trim()
                }
            );
        }


        /// <summary>
        /// Busca socios para el formulario compartido frmBusquedas.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="request">Filtro y paginación.</param>
        /// <returns>Lista paginada de socios.</returns>
        public ErrorDto<List<FrmVivGarantiaSocioItem>> Viv_GarantiaSocios_Buscar(
            int codEmpresa,
            FrmVivGarantiaSociosBuscarRequest request)
        {
            const string query = @"
SELECT
    RTRIM(ISNULL(Cedula, '')) AS cedula,
    RTRIM(ISNULL(Nombre, '')) AS nombre,
    COUNT(1) OVER() AS total
FROM Socios
WHERE @filtro = ''
   OR Cedula LIKE '%' + @filtro + '%'
   OR Nombre LIKE '%' + @filtro + '%'
ORDER BY Nombre
OFFSET @first ROWS
FETCH NEXT @rows ROWS ONLY;";

            return DbHelper.ExecuteListQuery<FrmVivGarantiaSocioItem>(
                _portalDb,
                codEmpresa,
                query,
                new
                {
                    filtro = request.filtro.Trim(),
                    first = request.first,
                    rows = request.rows <= 0 ? 30 : request.rows
                }
            );
        }

        /// <summary>
        /// Guarda o modifica un dueño de garantía.
        /// Replica ObjAgregar.fxDerechosGarantia usando spCRDVivDerechosGarantia_A.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="request">Datos del dueño.</param>
        /// <returns>Resultado de la operación.</returns>
        public ErrorDto Viv_GarantiaDerecho_Guardar(
            int codEmpresa,
            FrmVivGarantiaDerechoGuardarRequest request)
        {
            const string query = @"
EXEC dbo.spCRDVivDerechosGarantia_A
    @Actualiza,
    @Cedula,
    @IdGarantia,
    @Provincia,
    @Canton,
    @Distrito,
    @Nombre,
    @Direccion,
    @RegistroUsuario,
    @RegistroFecha;";

            var resp = DbHelper.ExecuteNonQuery(
                    _portalDb,
                    codEmpresa,
                    query,
                    new
                    {
                        Actualiza = request.actualiza,
                        Cedula = request.cedula.Trim(),
                        IdGarantia = request.id_garantia,
                        Provincia = request.provincia.Trim(),
                        Canton = request.canton.Trim(),
                        Distrito = TextoONulo(request.distrito),
                        Nombre = request.nombre.Trim(),
                        Direccion = TextoONulo(request.direccion),
                        RegistroUsuario = request.registro_usuario.Trim(),
                        RegistroFecha = DateTime.Now
                    }
                );

            if (resp.Code >= 0)
            {
                RegistrarBitacora(
                    codEmpresa,
                    request.registro_usuario,
                    request.actualiza == 1 ? "MODIFICA - WEB" : "REGISTRA - WEB",
                    $"Dueño Garantía Id: {request.id_garantia}, Cédula: {request.cedula.Trim()}"
                );
            }

            return resp;
        }

        /// <summary>
        /// Borra un dueño registrado de una garantía.
        /// Replica ObjBorrar.fxDerechoDeGarantia de VB6.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="request">Id de garantía y cédula.</param>
        /// <returns>Resultado de la operación.</returns>
        public ErrorDto Viv_GarantiaDerecho_Borrar(
            int codEmpresa,
            FrmVivGarantiaDerechoBorrarRequest request)
        {
            const string query = @"
DELETE dbo.ViviendaDerechosGarantia
WHERE IdGarantia = @id_garantia
  AND Cedula = @cedula;";

            var resp = DbHelper.ExecuteNonQuery(
                    _portalDb,
                    codEmpresa,
                    query,
                    new
                    {
                        id_garantia = request.id_garantia,
                        cedula = request.cedula.Trim()
                    }
                );

            if (resp.Code >= 0)
            {
                RegistrarBitacora(
                    codEmpresa,
                    request.registro_usuario,
                    "BORRA - WEB",
                    $"Dueño Garantía Id: {request.id_garantia}, Cédula: {request.cedula.Trim()}"
                );
            }

            return resp;
        }

        /// <summary>
        /// Valida si existe un contacto de vivienda por tipo profesional.
        /// Replica fxTraerExisteContacto de VB6.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="idContacto">Id del contacto.</param>
        /// <param name="tipoProfesional">Tipo profesional: I ingeniero, A abogado.</param>
        /// <returns>True si existe.</returns>
        public ErrorDto<bool> Viv_GarantiaContacto_Existe(
            int codEmpresa,
            long idContacto,
            string tipoProfesional)
        {
            const string query = @"
                SELECT
                    CASE WHEN COUNT(1) > 0 THEN CAST(1 AS bit) ELSE CAST(0 AS bit) END AS existe
                FROM ViviendaContactos
                WHERE TipoProfesional = @tipo_profesional
                  AND IdContacto = @id_contacto;";

            return DbHelper.ExecuteSingleQuery(
                _portalDb,
                codEmpresa,
                query,
                false,
                new
                {
                    id_contacto = idContacto,
                    tipo_profesional = tipoProfesional.Trim()
                }
            );
        }

        /// <summary>
        /// Guarda el avalúo posterior de una garantía.
        /// Replica ObjAgregar.fxRegistroAvaluoPosterior usando spCRDVivGarantiaAvaluo_Posterior.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="request">Datos del avalúo posterior.</param>
        /// <returns>Resultado de la operación.</returns>
        public ErrorDto Viv_GarantiaAvaluoPosterior_Guardar(
            int codEmpresa,
            FrmVivGarantiaAvaluoPosteriorRequest request)
        {
            const string query = @"
                EXEC dbo.spCRDVivGarantiaAvaluo_Posterior
                    @IdGarantia,
                    @IdContacto,
                    @FechaInspeccion,
                    @ValorTerreno,
                    @ValorConstruccion,
                    @ObservacionesAvaluo,
                    @RegistroUsuario,
                    @RegistroFecha,
                    @Viaticos,
                    @Tipo_Poliza,
                    @IdAbogado;";

            return DbHelper.ExecuteNonQuery(
                _portalDb,
                codEmpresa,
                query,
                new
                {
                    IdGarantia = request.id_garantia,
                    IdContacto = request.id_ingeniero,
                    FechaInspeccion = request.fecha_inspeccion?.ToString("yyyy-MM-dd"),
                    ValorTerreno = request.valor_terreno,
                    ValorConstruccion = request.valor_construccion,
                    ObservacionesAvaluo = string.IsNullOrWhiteSpace(request.observaciones_avaluo)
                        ? null
                        : request.observaciones_avaluo.Trim(),
                    RegistroUsuario = request.registro_usuario.Trim(),
                    RegistroFecha = (string?)null,
                    Viaticos = request.viaticos,
                    Tipo_Poliza = request.tipo_poliza.Trim(),
                    IdAbogado = request.id_abogado
                }
            );
        }

        #endregion

        #region Historial del Tramite

        /// <summary>
        /// Obtiene la información del historial del trámite por garantía y tipo profesional.
        /// Replica spCRDVivInfoTramite_T usado por VB6.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="idGarantia">Id de garantía.</param>
        /// <param name="tipo">Tipo profesional: I ingeniero, A abogado.</param>
        /// <returns>Información del trámite.</returns>
        public ErrorDto<FrmVivGarantiaHistorialRawItem?> Viv_GarantiaHistorial_ObtenerPorTipo(
            int codEmpresa,
            long idGarantia,
            string tipo)
        {
            const string query = @"
              EXEC spCRDVivInfoTramite_T @IdGarantia, @tipo;";

            return DbHelper.ExecuteSingleQuery(
                _portalDb,
                codEmpresa,
                query,
                new FrmVivGarantiaHistorialRawItem(),
                new
                {
                    IdGarantia = idGarantia,
                    tipo = tipo.Trim()
                }
            );
        }

        #endregion

        #region Fincas

        /// <summary>
        /// Obtiene la lista de fincas asociadas a una operación o expediente.
        /// Replica sbFincas_Asociadas del VB6 usando spCrd_Fincas_Asociadas.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="request">Operación o expediente.</param>
        /// <returns>Lista de fincas asociadas.</returns>
        public ErrorDto<List<FrmVivGarantiaFincaAsociadaItem>> Viv_GarantiaFincasAsociadas_Listar(
            int codEmpresa,
            FrmVivGarantiaCargaRequest request)
        {
            return _mHipotecario.sbFincas_Asociadas(codEmpresa, request);
        }

        #endregion

        #region Notas

        /// <summary>
        /// Obtiene las notas del trámite por garantía y tipo profesional.
        /// Replica sbHipoteca_Tramite_Notas de VB6 usando spCrdViv_Garantia_TramiteNotas.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="request">Id de garantía y tipo profesional: A abogado, I ingeniero.</param>
        /// <returns>Lista de notas del trámite.</returns>
        public ErrorDto<List<FrmVivGarantiaNotaTramiteRawItem>> Viv_GarantiaNotas_Listar(
            int codEmpresa,
            FrmVivGarantiaNotasRequest request)
        {
            const string query = @"
                EXEC spCrdViv_Garantia_TramiteNotas @GarantiaId, @TipoProfesional;";

            return DbHelper.ExecuteListQuery<FrmVivGarantiaNotaTramiteRawItem>(
                _portalDb,
                codEmpresa,
                query,
                new
                {
                    GarantiaId = request.id_garantia,
                    TipoProfesional = request.tipo.Trim()
                }
            );
        }

        #endregion

        /// <summary>
        /// Convierte valores booleanos a smallint para mantener compatibilidad con el SP legado.
        /// </summary>
        private static short BoolSmallInt(bool valor)
        {
            return Convert.ToInt16(valor);
        }

        private static void GuardarPropiedad(
            IDbConnection conn, IDbTransaction transaccion, long idGarantia, FrmVivGarantiaGuardarRequest datos)
        {
            // Los clientes anteriores omiten estos campos. Una cadena vacía borra el valor.
            const string sql = @"
                UPDATE dbo.ViviendaGarantia
                SET Latitud = CASE WHEN @actualizar_caracteristicas = 1 THEN @latitud ELSE COALESCE(@latitud, Latitud) END,
                    Longitud = CASE WHEN @actualizar_caracteristicas = 1 THEN @longitud ELSE COALESCE(@longitud, Longitud) END,
                    AnioConstruccion = CASE WHEN @actualizar_caracteristicas = 1 THEN @anio_construccion ELSE COALESCE(@anio_construccion, AnioConstruccion) END,
                    BienAsegurado = CASE WHEN @actualizar_caracteristicas = 1 THEN @bien_asegurado ELSE COALESCE(@bien_asegurado, BienAsegurado) END,
                    CasaEsquinera = CASE WHEN @actualizar_caracteristicas = 1 THEN @casa_esquinera ELSE COALESCE(@casa_esquinera, CasaEsquinera) END,
                    NumeroPlantas = CASE WHEN @actualizar_caracteristicas = 1 THEN @numero_plantas ELSE COALESCE(@numero_plantas, NumeroPlantas) END,
                    MaterialConstruccion = CASE WHEN @actualizar_caracteristicas = 1 THEN @material_construccion ELSE COALESCE(@material_construccion, MaterialConstruccion) END,
                    Naturaleza = CASE WHEN @naturaleza IS NULL THEN Naturaleza ELSE NULLIF(@naturaleza, '') END,
                    LinderoNorte = CASE WHEN @lindero_norte IS NULL THEN LinderoNorte ELSE NULLIF(@lindero_norte, '') END,
                    LinderoSur = CASE WHEN @lindero_sur IS NULL THEN LinderoSur ELSE NULLIF(@lindero_sur, '') END,
                    LinderoEste = CASE WHEN @lindero_este IS NULL THEN LinderoEste ELSE NULLIF(@lindero_este, '') END,
                    LinderoOeste = CASE WHEN @lindero_oeste IS NULL THEN LinderoOeste ELSE NULLIF(@lindero_oeste, '') END,
                    LinderoNoroeste = CASE WHEN @lindero_noroeste IS NULL THEN LinderoNoroeste ELSE NULLIF(@lindero_noroeste, '') END,
                    LinderoSuroeste = CASE WHEN @lindero_suroeste IS NULL THEN LinderoSuroeste ELSE NULLIF(@lindero_suroeste, '') END,
                    LinderoSureste = CASE WHEN @lindero_sureste IS NULL THEN LinderoSureste ELSE NULLIF(@lindero_sureste, '') END,
                    LinderoNoreste = CASE WHEN @lindero_noreste IS NULL THEN LinderoNoreste ELSE NULLIF(@lindero_noreste, '') END
                WHERE IdGarantia = @idGarantia;
                IF @@ROWCOUNT <> 1 THROW 50001, 'No se pudo actualizar la propiedad.', 1;";

            conn.Execute(sql, new
            {
                idGarantia,
                actualizar_caracteristicas = datos.actualizar_caracteristicas ?? false,
                datos.latitud,
                datos.longitud,
                datos.anio_construccion,
                bien_asegurado = TextoONulo(datos.bien_asegurado),
                datos.casa_esquinera,
                numero_plantas = TextoONulo(datos.numero_plantas),
                material_construccion = TextoONulo(datos.material_construccion),
                naturaleza = datos.naturaleza?.Trim(),
                lindero_norte = datos.lindero_norte?.Trim(),
                lindero_sur = datos.lindero_sur?.Trim(),
                lindero_este = datos.lindero_este?.Trim(),
                lindero_oeste = datos.lindero_oeste?.Trim(),
                lindero_noroeste = datos.lindero_noroeste?.Trim(),
                lindero_suroeste = datos.lindero_suroeste?.Trim(),
                lindero_sureste = datos.lindero_sureste?.Trim(),
                lindero_noreste = datos.lindero_noreste?.Trim()
            }, transaccion);
        }

        /// <summary>
        /// Normaliza textos vacíos como null para enviar a base de datos.
        /// </summary>
        private static string? TextoONulo(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor))
            {
                return null;
            }

            return valor.Trim();
        }

        /// <summary>
        /// Registra movimientos de garantía hipotecaria en bitácora.
        /// </summary>
        private void RegistrarBitacora(int codEmpresa, string usuario, string movimiento, string detalle)
        {
            _bitacora.Bitacora(new BitacoraInsertarDto
            {
                EmpresaId = codEmpresa,
                Usuario = usuario.Trim().ToUpperInvariant(),
                DetalleMovimiento = detalle,
                Movimiento = movimiento,
                Modulo = vModulo
            });
        }
    }
}
