using Galileo.Models;
using Galileo.Models.Security;

namespace Galileo.DataBaseTier.ProGrX.Fondos
{
    public partial class FrmFndPlanesDb
    {
        private const int ModuloFondos = 18;

        private const string SqlDetalleBitacoraPlan = @"
                    SELECT CONCAT('Plan:', RTRIM(P.cod_plan), '-', RTRIM(P.descripcion),
                                  ' Operadora:', RTRIM(O.descripcion))
                    FROM dbo.FND_Planes P
                    LEFT JOIN dbo.FND_Operadoras O ON O.cod_operadora = P.cod_operadora
                    WHERE P.cod_operadora = @codoperadora
                      AND P.cod_plan = @codplan;";

        private readonly IConfiguration _config;
        private readonly MSecurityMainDb _securityMainDb;

        public FrmFndPlanesDb(IConfiguration config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _securityMainDb = new MSecurityMainDb(_config);
        }

        #region Helpers

        /// <summary>
        /// Crea una instancia de acceso al portal usando la configuración inyectada.
        /// </summary>
        /// <returns>Instancia de PortalDB configurada.</returns>
        private PortalDB CreatePortalDb() => new(_config);

        /// <summary>
        /// Normaliza valores de texto recibidos desde filtros o formularios.
        /// </summary>
        /// <param name="valor">Valor original.</param>
        /// <returns>Texto sin espacios externos o cadena vacía.</returns>
        private static string NormalizarTexto(string? valor) => (valor ?? string.Empty).Trim();

        /// <summary>
        /// Obtiene el texto de bitácora de un plan, con el mismo formato del VB6.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="codOperadora">Código de operadora.</param>
        /// <param name="codPlan">Código del plan.</param>
        /// <returns>Detalle del movimiento.</returns>
        private string ObtenerDetalleBitacora(int codEmpresa, int codOperadora, string codPlan)
        {
            var detalle = DbHelper.ExecuteSingleQuery(
                CreatePortalDb(),
                codEmpresa,
                SqlDetalleBitacoraPlan,
                string.Empty,
                new { codoperadora = codOperadora, codplan = codPlan });

            return string.IsNullOrWhiteSpace(detalle.Result) ? $"Plan:{codPlan}" : detalle.Result;
        }

        /// <summary>
        /// Registra en bitácora un movimiento sobre un plan.
        /// </summary>
        /// <param name="codEmpresa">Código de empresa.</param>
        /// <param name="usuario">Usuario que realiza la operación.</param>
        /// <param name="movimiento">Registra, Modifica o Borra.</param>
        /// <param name="detalle">Detalle del movimiento.</param>
        private void RegistrarBitacora(int codEmpresa, string usuario, string movimiento, string detalle)
        {
            _securityMainDb.Bitacora(new BitacoraInsertarDto
            {
                EmpresaId = codEmpresa,
                Usuario = NormalizarTexto(usuario),
                Movimiento = movimiento,
                DetalleMovimiento = detalle,
                Modulo = ModuloFondos
            });
        }

        #endregion

    }

}
