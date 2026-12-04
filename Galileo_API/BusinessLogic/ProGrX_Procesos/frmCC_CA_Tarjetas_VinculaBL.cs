using Galileo_API.DataBaseTier.ProGrX_Procesos;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX_Procesos;

namespace Galileo_API.BusinessLogic.ProGrX_Procesos;

public sealed class FrmCcCaTarjetasVinculaBL
{
    private readonly FrmCcCaTarjetasVinculaDB _db;
    public FrmCcCaTarjetasVinculaBL(IConfiguration config) => _db = new(config);

    public ErrorDto<CcCaTarjetasInicialData?> CC_CA_Tarjetas_Vincula_Inicializar(int codEmpresa) =>
        _db.CC_CA_Tarjetas_Vincula_Inicializar(codEmpresa);

    public ErrorDto<List<CcCaTarjetasData>> CC_CA_Tarjetas_Vincula_Tarjetas_Consultar(int codEmpresa, CcCaTarjetasBuscarRequest request) =>
        _db.CC_CA_Tarjetas_Vincula_Tarjetas_Consultar(codEmpresa, request);

    public ErrorDto<List<CcCaTarjetasOperacionData>> CC_CA_Tarjetas_Vincula_Operaciones_Consultar(int codEmpresa, CcCaTarjetasOperacionesRequest request) =>
        _db.CC_CA_Tarjetas_Vincula_Operaciones_Consultar(codEmpresa, request);

    public ErrorDto<List<CcCaTarjetasVencimientoData>> CC_CA_Tarjetas_Vincula_Vencimientos_Consultar(int codEmpresa, CcCaTarjetasVencimientoRequest request) =>
        _db.CC_CA_Tarjetas_Vincula_Vencimientos_Consultar(codEmpresa, request);

    public ErrorDto<List<CcCaTarjetasPersonaBusquedaData>> CC_CA_Tarjetas_Vincula_Personas_Consultar(int codEmpresa, string filtro) =>
        _db.CC_CA_Tarjetas_Vincula_Personas_Consultar(codEmpresa, filtro);

    public ErrorDto<CcCaTarjetasProcesoData> CC_CA_Tarjetas_Vincula_Operacion_Vincular(int codEmpresa, string usuario, CcCaTarjetasOperacionRequest request) =>
        _db.CC_CA_Tarjetas_Vincula_Operacion_Vincular(codEmpresa, usuario, request);

    public ErrorDto<CcCaTarjetasProcesoData> CC_CA_Tarjetas_Vincula_Operacion_Desvincular(int codEmpresa, string usuario, CcCaTarjetasOperacionRequest request) =>
        _db.CC_CA_Tarjetas_Vincula_Operacion_Desvincular(codEmpresa, usuario, request);

    public ErrorDto<CcCaTarjetasProcesoData> CC_CA_Tarjetas_Vincula_Automatica_Ejecutar(int codEmpresa, string usuario) =>
        _db.CC_CA_Tarjetas_Vincula_Automatica_Ejecutar(codEmpresa, usuario);

    public ErrorDto<List<CcCaTarjetasNotificacionData>> CC_CA_Tarjetas_Vincula_Notificaciones_Enviar(int codEmpresa, string usuario, CcCaTarjetasNotificarRequest request) =>
        _db.CC_CA_Tarjetas_Vincula_Notificaciones_Enviar(codEmpresa, usuario, request);

    public ErrorDto<string> CC_CA_Tarjetas_Vincula_Boleta_Obtener(int codEmpresa, string usuario, CcCaTarjetasOperacionRequest request) =>
        _db.CC_CA_Tarjetas_Vincula_Boleta_Obtener(codEmpresa, usuario, request);

}
