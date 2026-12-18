using Galileo.DataBaseTier.ProGrX_Beneficios;
using Galileo.Models.AF;
using Galileo.Models.ERROR;

namespace Galileo.BusinessLogic.ProGrX_Beneficios
{
    /// <summary>
    /// Valida los permisos de Beneficios de un usuario. Sin registro de permisos el usuario queda en solo consulta.
    /// </summary>
    public class BeneficiosPermisosBL
    {
        public const string MensajeSinPermiso = "No tiene permisos para realizar esta acción";

        private readonly BeneficiosPermisosDB _db;

        public BeneficiosPermisosBL(IConfiguration config)
        {
            _db = new BeneficiosPermisosDB(config);
        }

        /// <summary>
        /// Valida que el usuario tenga el permiso en la categoría del beneficio indicado.
        /// Si no se indica beneficio, basta con tenerlo en alguna categoría.
        /// </summary>
        public ErrorDto Validar(int codEmpresa, string usuario, BenePermiso permiso, string? codBeneficio)
        {
            if (string.IsNullOrWhiteSpace(usuario))
            {
                return Denegado();
            }

            string? categoria = null;
            if (!string.IsNullOrWhiteSpace(codBeneficio))
            {
                var cat = _db.CategoriaBeneficio_Obtener(codEmpresa, codBeneficio.Trim());
                if (cat.Code == -1 || string.IsNullOrWhiteSpace(cat.Result))
                {
                    return Denegado();
                }

                categoria = cat.Result;
            }

            var filas = _db.PermisosUsuario_Obtener(codEmpresa, usuario);
            if (filas.Code == -1 || filas.Result == null)
            {
                return Denegado();
            }

            return Concede(filas.Result, permiso, categoria)
                ? new ErrorDto { Code = 0, Description = "Ok" }
                : Denegado();
        }

        /// <summary>
        /// Regla de evaluación: una categoría concede el permiso solo si todas sus filas lo conceden
        /// (puede haber filas duplicadas); sin filas no hay permiso.
        /// </summary>
        public static bool Concede(IEnumerable<BenePermisoFila> filas, BenePermiso permiso, string? codCategoria)
        {
            var seleccion = string.IsNullOrWhiteSpace(codCategoria)
                ? filas
                : filas.Where(f => string.Equals(f.COD_CATEGORIA?.Trim(), codCategoria.Trim(), StringComparison.OrdinalIgnoreCase));

            return seleccion
                .GroupBy(f => f.COD_CATEGORIA?.Trim().ToUpperInvariant() ?? string.Empty)
                .Any(g => g.All(f => Valor(f, permiso) != 0));
        }

        private static short Valor(BenePermisoFila fila, BenePermiso permiso) => permiso switch
        {
            BenePermiso.CambiarEstado => fila.I_CAMBIAR_ESTADO,
            BenePermiso.ModificaExpediente => fila.I_MODIFICA_EXPEDIENTE,
            BenePermiso.TrasladoTesoreria => fila.I_TRASLADO_TESORERIA,
            BenePermiso.PagoProgramar => fila.I_PAGO_PROGRAMAR,
            BenePermiso.PagoAprobarM => fila.I_PAGO_APROBAR_M,
            BenePermiso.PagoRealizar => fila.I_PAGO_REALIZAR,
            BenePermiso.IngresarSolicitud => fila.I_INGRESAR_SOLICITUD,
            BenePermiso.Periodo => fila.I_PERIODO,
            BenePermiso.PagoConsulta => fila.I_PAGO_CONSULTA,
            BenePermiso.Aprobar => fila.I_APROBAR,
            BenePermiso.Rechazar => fila.I_RECHAZAR,
            BenePermiso.Anular => fila.I_ANULAR,
            BenePermiso.DevolverResolucion => fila.I_DEVOLVER_RESOLUCION,
            _ => 0
        };

        private static ErrorDto Denegado() => new() { Code = -1, Description = MensajeSinPermiso };
    }
}
