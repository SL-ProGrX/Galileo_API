using Galileo.DataBaseTier;
using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo.Models.INV;

namespace Galileo.BusinessLogic
{
    public class FrmInvTranRequisicionesBL
    {
        private readonly FrmInvTranRequisicionesDB _db;

        public FrmInvTranRequisicionesBL(IConfiguration config)
        {
            _db = new FrmInvTranRequisicionesDB(config);
        }

        public ErrorDto<TranRequisicionData> InvTranRequisicion_Obtener(
            int CodEmpresa,
            int CodRequisicion,
            string usuario)
        {
            return _db.InvTranRequisicion_Obtener(CodEmpresa, CodRequisicion, usuario);
        }

        public ErrorDto<List<InvReqProduc>> InvRequesicionProduc_Obtener(
            int CodEmpresa,
            int CodRequisicion)
        {
            return _db.InvRequesicionProduc_Obtener(CodEmpresa, CodRequisicion);
        }

        public ErrorDto<TranRequisicionData> InvTranRequisicion_scroll(
            int CodEmpresa,
            int scrollValue,
            int? CodRequisicion)
        {
            return _db.InvTranRequisicion_scroll(
                CodEmpresa,
                scrollValue,
                CodRequisicion);
        }

        public ErrorDto InvTranRequisicion_Insertar(
            int CodEmpresa,
            TranRequisicionGuardarRequest request)
        {
            return _db.InvTranRequisicion_Insertar(CodEmpresa, request);
        }

        public ErrorDto InvTranRequisicion_Actualizar(
            int CodEmpresa,
            TranRequisicionGuardarRequest request,
            string usuario)
        {
            return _db.InvTranRequisicion_Actualizar(CodEmpresa, request, usuario);
        }

        public ErrorDto InvTranRequisicion_Autorizacion_Validar(
            int CodEmpresa,
            int CodRequisicion,
            string usuario)
        {
            return _db.InvTranRequisicion_Autorizacion_Validar(
                CodEmpresa,
                CodRequisicion,
                usuario);
        }

        public ErrorDto InvTranRequisicion_Resolver(
            int CodEmpresa,
            int CodRequisicion,
            string resolucion,
            string usuario)
        {
            return _db.InvTranRequisicion_Resolver(
                CodEmpresa,
                CodRequisicion,
                resolucion,
                usuario);
        }

        public ErrorDto InvTranRequisicion_Despacho_Guardar(
            int CodEmpresa,
            int CodRequisicion,
            List<InvReqDespachoLinea>? lineas,
            string usuario)
        {
            return _db.InvTranRequisicion_Despacho_Guardar(
                CodEmpresa,
                CodRequisicion,
                lineas,
                usuario);
        }

        public ErrorDto InvTranRequisicion_Procesar(
            int CodEmpresa,
            int CodRequisicion,
            string usuario)
        {
            return _db.InvTranRequisicion_Procesar(
                CodEmpresa,
                CodRequisicion,
                usuario);
        }

        public ErrorDto InvTranRequesicion_Eliminar(
            int CodEmpresa,
            int CodRequisicion)
        {
            return _db.InvTranRequesicion_Eliminar(
                CodEmpresa,
                CodRequisicion);
        }

        public ErrorDto InvRequesicionProduc_Insertar(
            int CodEmpresa,
            int CodRequisicion,
            List<InvReqProduc> producLineas,
            string usuario)
        {
            return _db.InvRequesicionProduc_Insertar(
                CodEmpresa,
                CodRequisicion,
                producLineas,
                usuario);
        }

        public ErrorDto<List<TranRequisicionData>> InvTranPlantilla_Obtener(
            int CodEmpresa,
            int? CodRequisicion,
            string? GeneraUser,
            string? GeneraFecha)
        {
            return _db.InvTranPlantilla_Obtener(
                CodEmpresa,
                CodRequisicion,
                GeneraUser,
                GeneraFecha);
        }

        public ErrorDto<List<TranRequisicionData>> InvTranRequisiciones_Lista(
            int CodEmpresa,
            string usuario,
            string columna,
            string estado)
        {
            return _db.InvTranRequisiciones_Lista(
                CodEmpresa,
                usuario,
                columna,
                estado);
        }

        public ErrorDto InvRequisicionProduc_Eliminar(
            int CodEmpresa,
            int CodRequisicion,
            int Linea,
            string usuario)
        {
            return _db.InvRequisicionProduc_Eliminar(
                CodEmpresa,
                CodRequisicion,
                Linea,
                usuario);
        }

        public ErrorDto<List<CatalogosLista>> UENS_Obtener(int CodEmpresa)
        {
            return _db.UENS_Obtener(CodEmpresa);
        }

        public ErrorDto<List<InvRequsUsuarioRecibe>>
            UsuarioRecibeLista_Obtener(
                int CodEmpresa,
                string cod_unidad)
        {
            return _db.UsuarioRecibeLista_Obtener(
                CodEmpresa,
                cod_unidad);
        }

        public ErrorDto<List<InvRequsUsuarioRecibe>>
            UsuariosActivoLista_Obtener(int CodEmpresa)
        {
            return _db.UsuariosActivoLista_Obtener(CodEmpresa);
        }

        public ErrorDto<InvRequesicionesActivosLista>
            ProductosRequesicionesActivo_Obtener(
                int CodEmpresa,
                string invReqFiltros)
        {
            return _db.ProductosRequesicionesActivo_Obtener(
                CodEmpresa,
                invReqFiltros);
        }

        public ErrorDto<List<string>> ObtenerUsuario(int CodEmpresa)
        {
            return _db.ObtenerUsuario(CodEmpresa);
        }
    }
}