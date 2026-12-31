using Galileo.DataBaseTier;
using Galileo.Models.ERROR;
using Galileo.Models.GA;

namespace Galileo.BusinessLogic
{
    public class FrmGaDocumentosBl
    {
        readonly FrmGaDocumentosDb DbfrmGA_Documentos;

        public FrmGaDocumentosBl(IConfiguration config)
        {
            DbfrmGA_Documentos = new FrmGaDocumentosDb(config);
        }

        public ErrorDto<List<TiposDocumentosArchivosDto>> TiposDocumentos_Obtener(int CodEmpresa, string Usuario, string Modulo)
        {
            return DbfrmGA_Documentos.TiposDocumentos_Obtener(CodEmpresa, Usuario, Modulo);
        }


        public ErrorDto Documentos_Insertar(int CodEmpresa, DocumentosArchivoDto documentInfo)
        {
            return DbfrmGA_Documentos.Documentos_Insertar(CodEmpresa, documentInfo);
        }

        public List<DocumentosArchivoDto> Documentos_Obtener(GaDocumento filtros)
        {
            return DbfrmGA_Documentos.Documentos_Obtener(filtros);
        }

        public ErrorDto<List<DocumentosArchivoDto>> Documentos_Backup_Obtener(int CodEmpresa, GaDocumento filtros)
        {
            return DbfrmGA_Documentos.Documentos_Backup_Obtener(CodEmpresa, filtros);
        }

        public ErrorDto Documentos_RegistrarConsulta(int CodEmpresa, GaDocumentoMovimientoRequest request)
        {
            return DbfrmGA_Documentos.Documentos_RegistrarConsulta(CodEmpresa, request);
        }

        public ErrorDto<List<GaDocumentoBitacoraDto>> Documentos_Bitacora_Obtener(int CodEmpresa, long fileId)
        {
            return DbfrmGA_Documentos.Documentos_Bitacora_Obtener(CodEmpresa, fileId);
        }

        public ErrorDto Documentos_Restaurar(int CodEmpresa, GaDocumentoMovimientoRequest request)
        {
            return DbfrmGA_Documentos.Documentos_Restaurar(CodEmpresa, request);
        }

        public ErrorDto<GaAlmacenamientoDto> Almacenamiento_Obtener(int CodEmpresa)
        {
            return DbfrmGA_Documentos.Almacenamiento_Obtener(CodEmpresa);
        }

        public ErrorDto Documentos_Eliminar(int CodEmpresa, GaDocumentoEliminarRequest request)
        {
            return DbfrmGA_Documentos.Documentos_Eliminar(CodEmpresa, request);
        }
    }
}