using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX_Procesos;
using Galileo.Models.Security;
using Newtonsoft.Json;
using System.ComponentModel.DataAnnotations;

namespace Galileo_API.DataBaseTier.ProGrX_Procesos;

public sealed class FrmCcCaTarjetasVinculaDB
{
    private readonly PortalDB _portal;
    private readonly MSecurityMainDb _security;
    private readonly MReportingServicesDB _reportes;

    public FrmCcCaTarjetasVinculaDB(IConfiguration config)
    {
        _portal = new PortalDB(config);
        _security = new MSecurityMainDb(config);
        _reportes = new MReportingServicesDB(config);
    }

    /// <summary>
    /// Obtiene el día del servidor y el corte inicial a treinta días.
    /// </summary>
    /// <param name="codEmpresa"></param>
    /// <returns></returns>
    public ErrorDto<CcCaTarjetasInicialData?> CC_CA_Tarjetas_Vincula_Inicializar(int codEmpresa) =>
        DbHelper.ExecuteSingleQuery<CcCaTarjetasInicialData>(_portal, codEmpresa,
            "select convert(char(10),getdate(),23) inicio, convert(char(10),dateadd(day,30,getdate()),23) corte");

    /// <summary>
    /// Consulta las tarjetas con los filtros originales.
    /// </summary>
    /// <param name="codEmpresa"></param>
    /// <param name="request"></param>
    /// <returns></returns>
    public ErrorDto<List<CcCaTarjetasData>> CC_CA_Tarjetas_Vincula_Tarjetas_Consultar(
        int codEmpresa, CcCaTarjetasBuscarRequest request) =>
        DbHelper.ExecuteListQuery<CcCaTarjetasData>(_portal, codEmpresa,
            "exec dbo.spPrm_CA_Tarjetas_Vincula_Lista @Cedula, @Nombre, @OpsActivas",
            new { Cedula = (request.cedula ?? string.Empty).Trim(), Nombre = (request.nombre ?? string.Empty).Trim(), OpsActivas = request.activas ? 1 : 0 });

    /// <summary>
    /// Obtiene operaciones y su estado de vinculación para la tarjeta seleccionada.
    /// </summary>
    /// <param name="codEmpresa"></param>
    /// <param name="request"></param>
    /// <returns></returns>
    public ErrorDto<List<CcCaTarjetasOperacionData>> CC_CA_Tarjetas_Vincula_Operaciones_Consultar(
        int codEmpresa, CcCaTarjetasOperacionesRequest request) =>
        DbHelper.ExecuteListQuery<CcCaTarjetasOperacionData>(_portal, codEmpresa,
            "exec dbo.spPrm_CA_Tarjetas_Vincula_Operaciones_Lista @Tarjeta, @Cedula, @Activas",
            new { Tarjeta = request.tarjeta_numero.Trim(), Cedula = request.cedula.Trim(), Activas = request.activas ? 1 : 0 });

    /// <summary>
    /// Consulta los vencimientos sin alterar la interpretación del corte del procedimiento.
    /// </summary>
    /// <param name="codEmpresa"></param>
    /// <param name="request"></param>
    /// <returns></returns>
    public ErrorDto<List<CcCaTarjetasVencimientoData>> CC_CA_Tarjetas_Vincula_Vencimientos_Consultar(
    int codEmpresa, CcCaTarjetasVencimientoRequest request)
    {
        try
        {
            if (request.inicio is not DateTime inicio ||
                request.corte is not DateTime corte ||
                inicio.Date > corte.Date)
            {
                return DbHelper.CreateErrorResponse<List<CcCaTarjetasVencimientoData>>(
                    "El rango de fechas no es válido.");
            }

            using var connection = DbHelper.OpenConnection(_portal, codEmpresa);
            connection.Open();

            var filas = connection.Query<CcCaTarjetasVencimientoData>(
                "exec dbo.spPrm_CA_Tarjetas_Vencimiento @Inicio, @Corte, @OpsActivas",
                new
                {
                    Inicio = inicio.Date,
                    Corte = corte.Date,
                    OpsActivas = request.activas ? 1 : 0
                }).ToList();

            return DbHelper.CreateOkResponse(filas);
        }
        catch (Exception)
        {
            return DbHelper.CreateErrorResponse<List<CcCaTarjetasVencimientoData>>(
                "No fue posible consultar los vencimientos.");
        }
    }

    /// <summary>
    /// Busca personas para la selección F4, sin recibir SQL desde el navegador.
    /// </summary>
    /// <param name="codEmpresa"></param>
    /// <param name="filtro"></param>
    /// <returns></returns>
    public ErrorDto<List<CcCaTarjetasPersonaBusquedaData>> CC_CA_Tarjetas_Vincula_Personas_Consultar(
        int codEmpresa, string filtro) =>
        DbHelper.ExecuteListQuery<CcCaTarjetasPersonaBusquedaData>(_portal, codEmpresa,
            """
            select top (100) rtrim(cedula) cedula, rtrim(cedular) cedular, rtrim(nombre) nombre
            from SOCIOS
            where cedula like @Filtro or cedular like @Filtro or nombre like @Filtro
            order by nombre,cedula
            """, new { Filtro = "%" + filtro.Trim() + "%" });

    /// <summary>
    /// Vincula la operación y registra la bitácora solo cuando Pass es uno.
    /// </summary>
    /// <param name="codEmpresa"></param>
    /// <param name="usuario"></param>
    /// <param name="request"></param>
    /// <returns></returns>
    public ErrorDto<CcCaTarjetasProcesoData> CC_CA_Tarjetas_Vincula_Operacion_Vincular(
        int codEmpresa, string usuario, CcCaTarjetasOperacionRequest request) =>
        CC_CA_Tarjetas_Vincula_Operacion_Procesar(codEmpresa, usuario, request, true);

    /// <summary>
    /// Desvincula la operación mediante el mismo procedimiento
    /// </summary>
    /// <param name="codEmpresa"></param>
    /// <param name="usuario"></param>
    /// <param name="request"></param>
    /// <returns></returns>
    public ErrorDto<CcCaTarjetasProcesoData> CC_CA_Tarjetas_Vincula_Operacion_Desvincular(
        int codEmpresa, string usuario, CcCaTarjetasOperacionRequest request) =>
        CC_CA_Tarjetas_Vincula_Operacion_Procesar(codEmpresa, usuario, request, false);

    /// <summary>
    /// Ejecuta el cambio de asociación con parámetros y verifica el resultado funcional.
    /// </summary>
    /// <param name="codEmpresa"></param>
    /// <param name="usuario"></param>
    /// <param name="request"></param>
    /// <param name="vincular"></param>
    /// <returns></returns>
    private ErrorDto<CcCaTarjetasProcesoData> CC_CA_Tarjetas_Vincula_Operacion_Procesar(
        int codEmpresa, string usuario, CcCaTarjetasOperacionRequest request, bool vincular)
    {
        try
        {
            CC_CA_Tarjetas_Vincula_Request_Validar(request);
            using var connection = DbHelper.OpenConnection(_portal, codEmpresa);
            connection.Open();
            var resultado = connection.QueryFirstOrDefault<CcCaTarjetasProcesoData>(
                "exec dbo.spPrm_CA_Tarjetas_Vincula_Operacion @Tarjeta, @Cedula, @Operacion, @Accion, @Usuario",
                new
                {
                    Tarjeta = request.tarjeta_numero.Trim(),
                    Cedula = request.cedula.Trim(),
                    Operacion = request.id_solicitud,
                    Accion = vincular ? 1 : 0,
                    Usuario = usuario
                });
            return CC_CA_Tarjetas_Vincula_Resultado_Resolver(codEmpresa, usuario, resultado);
        }
        catch (Exception)
        {
            return DbHelper.CreateErrorResponse<CcCaTarjetasProcesoData>(
                "No fue posible confirmar el cambio. Consulte las operaciones antes de reintentar.");
        }
    }

    /// <summary>Ejecuta la vinculación automática de retenciones renovadas.</summary>
    public ErrorDto<CcCaTarjetasProcesoData> CC_CA_Tarjetas_Vincula_Automatica_Ejecutar(int codEmpresa, string usuario)
    {
        try
        {
            using var connection = DbHelper.OpenConnection(_portal, codEmpresa);
            connection.Open();
            var resultado = connection.QueryFirstOrDefault<CcCaTarjetasProcesoData>(
                "exec dbo.spPrm_CA_Tarjetas_Vinculacion_Automatica @Usuario", new { Usuario = usuario }, commandTimeout: 300);
            return CC_CA_Tarjetas_Vincula_Resultado_Resolver(codEmpresa, usuario, resultado);
        }
        catch (Exception)
        {
            return DbHelper.CreateErrorResponse<CcCaTarjetasProcesoData>(
                "No fue posible confirmar la vinculación automática. Consulte los resultados antes de repetirla.");
        }
    }

    /// <summary>Procesa la respuesta y distingue un fallo de bitácora de un cambio ya aplicado.</summary>
    private ErrorDto<CcCaTarjetasProcesoData> CC_CA_Tarjetas_Vincula_Resultado_Resolver(
        int codEmpresa, string usuario, CcCaTarjetasProcesoData? resultado)
    {
        if (resultado is null)
            return DbHelper.CreateErrorResponse<CcCaTarjetasProcesoData>("El procedimiento no devolvió Pass/Mensaje. Verifique el estado antes de repetir.");
        if (resultado.pass != 1)
            return DbHelper.CreateErrorResponse(resultado.mensaje, -2, resultado);
        var bitacora = _security.Bitacora(new BitacoraInsertarDto
        {
            EmpresaId = codEmpresa,
            Usuario = usuario,
            Modulo = 10,
            Movimiento = resultado.movimiento,
            DetalleMovimiento = resultado.mensaje
        });
        if (bitacora.Code != 0)
            resultado.advertencia = "El proceso se aplicó, pero no se pudo registrar la bitácora. No repita el proceso.";
        return DbHelper.CreateOkResponse(resultado, resultado.mensaje);
    }

    /// <summary>Notifica cada par tarjeta/persona una sola vez dentro de esta solicitud y conserva los resultados parciales.</summary>
    public ErrorDto<List<CcCaTarjetasNotificacionData>> CC_CA_Tarjetas_Vincula_Notificaciones_Enviar(
        int codEmpresa, string usuario, CcCaTarjetasNotificarRequest request)
    {
        var resultados = new List<CcCaTarjetasNotificacionData>();
        try
        {
            CC_CA_Tarjetas_Vincula_Request_Validar(request);
            foreach (var caso in request.casos)
                CC_CA_Tarjetas_Vincula_Request_Validar(caso);
            using var connection = DbHelper.OpenConnection(_portal, codEmpresa);
            connection.Open();
            var casos = request.casos.DistinctBy(x => (x.cedula.Trim(), x.tarjeta_numero.Trim()));
            foreach (var caso in casos)
            {
                var fila = new CcCaTarjetasNotificacionData
                {
                    cedula = caso.cedula.Trim(),
                    tarjeta_numero = caso.tarjeta_numero.Trim()
                };
                resultados.Add(fila);
                try
                {
                    connection.Execute("exec dbo.spPrm_CA_Tarjetas_Notificacion @Tarjeta, @Cedula, @Usuario",
                        new { Tarjeta = fila.tarjeta_numero, Cedula = fila.cedula, Usuario = usuario }, commandTimeout: 120);
                    fila.procesada = true;
                    fila.mensaje = "Solicitud de notificación procesada.";
                }
                catch (Exception)
                {
                    fila.mensaje = "No se pudo confirmar esta notificación. Verifique antes de reenviar.";
                    return DbHelper.CreateErrorResponse("El lote se detuvo. Revise los resultados; los casos anteriores no se revierten.", -1, resultados);
                }
            }
            return DbHelper.CreateOkResponse(resultados, "Solicitudes de notificación procesadas; no se ha verificado la entrega del correo.");
        }
        catch (Exception)
        {
            return DbHelper.CreateErrorResponse("No fue posible procesar las notificaciones.", -1, resultados);
        }
    }

    /// <summary>Genera la boleta mediante el motor existente y parámetros del RDL suministrado.</summary>
    public ErrorDto<string> CC_CA_Tarjetas_Vincula_Boleta_Obtener(
        int codEmpresa, string usuario, CcCaTarjetasOperacionRequest request)
    {
        try
        {
            CC_CA_Tarjetas_Vincula_Request_Validar(request);
            var reporte = _reportes.ReporteRDLC(new FrmReporteGlobal
            {
                codEmpresa = codEmpresa,
                usuario = usuario,
                cod_reporte = "P",
                nombreReporte = "Sys_CA_Tarjeta_Autorizacion",
                parametros = JsonConvert.SerializeObject(new
                {
                    Cedula = request.cedula.Trim(),
                    Tarjeta = request.tarjeta_numero.Trim(),
                    Operacion = request.id_solicitud
                })
            });
            return reporte.Code == 0 && reporte.Result is string pdf
                ? DbHelper.CreateOkResponse(pdf)
                : DbHelper.CreateErrorResponse<string>("No fue posible generar la boleta. Verifique el reporte y su procedimiento.");
        }
        catch (Exception)
        {
            return DbHelper.CreateErrorResponse<string>("No fue posible generar la boleta de autorización.");
        }
    }

    /// <summary>Verifica las anotaciones antes de ejecutar procesos con persistencia.</summary>
    private static void CC_CA_Tarjetas_Vincula_Request_Validar(object request) =>
        Validator.ValidateObject(request, new ValidationContext(request), validateAllProperties: true);
}
