using Galileo.BusinessLogic;
using Galileo.Models;
using Galileo.Models.ERROR;
using Galileo.Models.INV;
using Galileo_API.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Galileo.Controllers
{
    [Route("api/[controller]")]
    [Authorize]
    [ApiController]
    public class FrmInvTranRequisicionesController : ControllerBase
    {
        private readonly FrmInvTranRequisicionesBL _bl;

        public FrmInvTranRequisicionesController(IConfiguration config)
        {
            _bl = new FrmInvTranRequisicionesBL(config);
        }

        [HttpGet("InvTranRequisicion_Obtener")]
        public ErrorDto<TranRequisicionData> InvTranRequisicion_Obtener(
            int CodEmpresa,
            int CodRequisicion)
        {
            return _bl.InvTranRequisicion_Obtener(
                CodEmpresa,
                CodRequisicion,
                User.ObtenerUsuario());
        }

        [HttpGet("InvRequesicionProduc_Obtener")]
        public ErrorDto<List<InvReqProduc>> InvRequesicionProduc_Obtener(
            int CodEmpresa,
            int CodRequisicion)
        {
            return _bl.InvRequesicionProduc_Obtener(
                CodEmpresa,
                CodRequisicion);
        }

        [HttpGet("InvTranRequisicion_scroll")]
        public ErrorDto<TranRequisicionData> InvTranRequisicion_scroll(
            int CodEmpresa,
            int scrollValue,
            int? CodRequisicion)
        {
            return _bl.InvTranRequisicion_scroll(
                CodEmpresa,
                scrollValue,
                CodRequisicion);
        }

        [ValidateAntiForgeryToken]
        [HttpPost("InvTranRequisicion_Insertar")]
        public ErrorDto InvTranRequisicion_Insertar(
            int CodEmpresa,
            TranRequisicionGuardarRequest request)
        {
            return _bl.InvTranRequisicion_Insertar(CodEmpresa, request);
        }

        [ValidateAntiForgeryToken]
        [HttpPost("InvTranRequisicion_Actualizar")]
        public ErrorDto InvTranRequisicion_Actualizar(
            int CodEmpresa,
            TranRequisicionGuardarRequest request)
        {
            return _bl.InvTranRequisicion_Actualizar(CodEmpresa, request, User.ObtenerUsuario());
        }

        [ValidateAntiForgeryToken]
        [HttpPost("InvTranRequesicion_Eliminar")]
        public ErrorDto InvTranRequesicion_Eliminar(
            int CodEmpresa,
            int CodRequisicion)
        {
            return _bl.InvTranRequesicion_Eliminar(
                CodEmpresa,
                CodRequisicion);
        }

        [ValidateAntiForgeryToken]
        [HttpPost("InvRequesicionProduc_Insertar")]
        public ErrorDto InvRequesicionProduc_Insertar(
            int CodEmpresa,
            int CodRequisicion,
            List<InvReqProduc> producLineas)
        {
            return _bl.InvRequesicionProduc_Insertar(
                CodEmpresa,
                CodRequisicion,
                producLineas,
                User.ObtenerUsuario());
        }

        [HttpGet("InvTranRequisicion_Autorizacion_Validar")]
        public ErrorDto InvTranRequisicion_Autorizacion_Validar(
            int CodEmpresa,
            int CodRequisicion)
        {
            return _bl.InvTranRequisicion_Autorizacion_Validar(
                CodEmpresa,
                CodRequisicion,
                User.ObtenerUsuario());
        }

        [ValidateAntiForgeryToken]
        [HttpPost("InvTranRequisicion_Resolver")]
        public ErrorDto InvTranRequisicion_Resolver(
            int CodEmpresa,
            int CodRequisicion,
            string resolucion)
        {
            return _bl.InvTranRequisicion_Resolver(
                CodEmpresa,
                CodRequisicion,
                resolucion,
                User.ObtenerUsuario());
        }

        [ValidateAntiForgeryToken]
        [HttpPost("InvTranRequisicion_Despacho_Guardar")]
        public ErrorDto InvTranRequisicion_Despacho_Guardar(
            int CodEmpresa,
            int CodRequisicion,
            List<InvReqDespachoLinea> lineas)
        {
            return _bl.InvTranRequisicion_Despacho_Guardar(
                CodEmpresa,
                CodRequisicion,
                lineas,
                User.ObtenerUsuario());
        }

        [ValidateAntiForgeryToken]
        [HttpPost("InvTranRequisicion_Procesar")]
        public ErrorDto InvTranRequisicion_Procesar(
            int CodEmpresa,
            int CodRequisicion)
        {
            return _bl.InvTranRequisicion_Procesar(
                CodEmpresa,
                CodRequisicion,
                User.ObtenerUsuario());
        }

        [HttpGet("InvTranPlantilla_Obtener")]
        public ErrorDto<List<TranRequisicionData>> InvTranPlantilla_Obtener(
            int CodEmpresa,
            int? CodRequisicion,
            string? GeneraUser,
            string? GeneraFecha)
        {
            return _bl.InvTranPlantilla_Obtener(
                CodEmpresa,
                CodRequisicion,
                GeneraUser,
                GeneraFecha);
        }

        [HttpGet("InvTranRequisiciones_Lista")]
        public ErrorDto<List<TranRequisicionData>> InvTranRequisiciones_Lista(
            int CodEmpresa,
            string usuario,
            string columna,
            string estado)
        {
            return _bl.InvTranRequisiciones_Lista(
                CodEmpresa,
                usuario,
                columna,
                estado);
        }

        [ValidateAntiForgeryToken]
        [HttpPost("InvRequisicionProduc_Eliminar")]
        public ErrorDto InvRequisicionProduc_Eliminar(
            int CodEmpresa,
            int CodRequisicion,
            int Linea)
        {
            return _bl.InvRequisicionProduc_Eliminar(
                CodEmpresa,
                CodRequisicion,
                Linea,
                User.ObtenerUsuario());
        }

        [HttpGet("UENS_Obtener")]
        public ErrorDto<List<CatalogosLista>> UENS_Obtener(
            int CodEmpresa)
        {
            return _bl.UENS_Obtener(CodEmpresa);
        }

        [HttpGet("UsuarioRecibeLista_Obtener")]
        public ErrorDto<List<InvRequsUsuarioRecibe>>
            UsuarioRecibeLista_Obtener(
                int CodEmpresa,
                string cod_unidad)
        {
            return _bl.UsuarioRecibeLista_Obtener(
                CodEmpresa,
                cod_unidad);
        }

        [HttpGet("UsuariosActivoLista_Obtener")]
        public ErrorDto<List<InvRequsUsuarioRecibe>>
            UsuariosActivoLista_Obtener(int CodEmpresa)
        {
            return _bl.UsuariosActivoLista_Obtener(CodEmpresa);
        }

        [HttpGet("ProductosRequesicionesActivo_Obtener")]
        public ErrorDto<InvRequesicionesActivosLista>
            ProductosRequesicionesActivo_Obtener(
                int CodEmpresa,
                string invReqFiltros)
        {
            return _bl.ProductosRequesicionesActivo_Obtener(
                CodEmpresa,
                invReqFiltros);
        }

        [HttpGet("ObtenerUsuario")]
        public ErrorDto<List<string>> ObtenerUsuario(int CodEmpresa)
        {
            return _bl.ObtenerUsuario(CodEmpresa);
        }
    }
}