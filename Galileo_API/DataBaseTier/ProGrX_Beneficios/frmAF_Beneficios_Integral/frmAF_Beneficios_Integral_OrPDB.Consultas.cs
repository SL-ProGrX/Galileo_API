using Dapper;
using Newtonsoft.Json;
using Galileo.Models.AF;
using Galileo.Models.ERROR;

namespace Galileo.DataBaseTier.ProGrX_Beneficios
{
    public partial class FrmAfBeneficiosIntegralOrPDb
    {
        /// <summary>Resultado interno de la validación de existencia de orden de pago.</summary>
        private sealed record ValidaExisteResultado(int Codigo, string Mensaje);

        /// <summary>
        /// Obtiene el beneficio otorgado del socio según los filtros recibidos (JSON AfiBeneOtorgaFiltros).
        /// </summary>
        public ErrorDto<AfiBeneOtorgaData> AfiBeneOtorga_CedulaSocio_Obtener(int CodCliente, string Filtros)
        {
            var filtro = JsonConvert.DeserializeObject<AfiBeneOtorgaFiltros>(Filtros) ?? new AfiBeneOtorgaFiltros();

            const string sql = @"
                SELECT O.*, B.Descripcion, B.PAGOS_MULTIPLES
                FROM afi_bene_otorga O
                INNER JOIN afi_beneficios B ON O.cod_beneficio = B.cod_beneficio
                WHERE O.CEDULA = @cedula
                  AND (@categoria IS NULL OR B.COD_CATEGORIA = @categoria)
                  AND (@consec IS NULL OR O.CONSEC = @consec)
                  AND (@codBeneficio IS NULL OR O.COD_BENEFICIO = @codBeneficio)";

            var result = DbHelper.WithConn(CreatePortalDb(), CodCliente, connection =>
                connection.QueryFirstOrDefault<AfiBeneOtorgaData>(sql, new
                {
                    cedula = filtro.cedula,
                    categoria = filtro.categoria,
                    consec = filtro.consec,
                    codBeneficio = filtro.cod_beneficio
                }));

            return new ErrorDto<AfiBeneOtorgaData>
            {
                Code = result.Code,
                Description = result.Description,
                Result = result.Result
            };
        }

        /// <summary>
        /// Obtiene la tabla de pagos (órdenes) del beneficio del socio.
        /// </summary>
        public ErrorDto<List<AfiBeneIntegralOrP>> AfiBeneficioPagosTabla_Obtener(int CodCliente, string Cedula, string Cod_Beneficio, int Consec)
        {
            const string sql = @"SELECT * FROM afi_bene_pago
                                  WHERE cedula = @cedula AND cod_beneficio = @codBeneficio AND consec = @consec";

            var result = DbHelper.WithConn(CreatePortalDb(), CodCliente, connection =>
                connection.Query<AfiBeneIntegralOrP>(sql, new { cedula = Cedula, codBeneficio = Cod_Beneficio, consec = Consec }).ToList());

            return new ErrorDto<List<AfiBeneIntegralOrP>>
            {
                Code = result.Code,
                Description = result.Description,
                Result = result.Result ?? new List<AfiBeneIntegralOrP>()
            };
        }

        /// <summary>
        /// Valida si ya existe una orden de pago para el expediente y su estado de procesamiento.
        /// Code 0 = no existe; 1 = existe pendiente; 2 = ya procesada.
        /// </summary>
        public ErrorDto AfiBeneficioPagos_ValidaExiste(int CodCliente, string Cedula, string Cod_Beneficio, int Consec)
        {
            const string sqlExiste = @"
                IF EXISTS (SELECT 1 FROM afi_bene_pago WHERE cod_beneficio = @codBeneficio AND cedula = @cedula AND CONSEC = @consec)
                    SELECT 1 AS existe;
                ELSE
                    SELECT 0 AS existe;";

            const string sqlEstado = @"SELECT COUNT(*) FROM afi_bene_pago
                                        WHERE cod_beneficio = @codBeneficio AND cedula = @cedula AND CONSEC = @consec AND estado != 'S'";

            var result = DbHelper.WithConn(CreatePortalDb(), CodCliente, connection =>
            {
                var parametros = new { cedula = Cedula, codBeneficio = Cod_Beneficio, consec = Consec };

                var existe = connection.QueryFirstOrDefault<int>(sqlExiste, parametros);
                if (existe != 1)
                {
                    return new ValidaExisteResultado(0, "Ok");
                }

                var estadoValido = connection.QueryFirstOrDefault<int>(sqlEstado, parametros);
                return estadoValido == 0
                    ? new ValidaExisteResultado(1, "Ya existe una orden de pago para este expediente")
                    : new ValidaExisteResultado(2, "La orden de pago para este expediente ya fue procesada");
            });

            if (result.Code != 0)
            {
                return new ErrorDto { Code = -1, Description = result.Description };
            }

            var resultadoValidacion = result.Result!;
            return new ErrorDto { Code = resultadoValidacion.Codigo, Description = resultadoValidacion.Mensaje };
        }

        // Primera coincidencia por prioridad: persona, proveedor, último pago de beneficios y padrón.
        private const string SqlDestinatario = @"
            SELECT TOP 1 D.nombre, D.email, D.origen
            FROM (
                SELECT 1 AS prioridad, RTRIM(S.NOMBRE) AS nombre, RTRIM(ISNULL(S.AF_EMAIL, '')) AS email, 'S' AS origen
                FROM SOCIOS S
                WHERE S.CEDULA = @identificacion
                UNION ALL
                SELECT 2, RTRIM(P.DESCRIPCION), RTRIM(ISNULL(P.EMAIL, '')), 'P'
                FROM CXP_PROVEEDORES P
                WHERE REPLACE(P.CEDJUR, '-', '') = @identificacion
                UNION ALL
                SELECT 3, U.nombre, U.email, 'A'
                FROM (
                    SELECT TOP 1 RTRIM(A.T_BENEFICIARIO) AS nombre, RTRIM(ISNULL(A.T_EMAIL, '')) AS email
                    FROM AFI_BENE_PAGO A
                    WHERE A.T_IDENTIFICACION = @identificacion AND ISNULL(A.T_BENEFICIARIO, '') <> ''
                    ORDER BY A.REGISTRO_FECHA DESC
                ) U
                UNION ALL
                SELECT 4, RTRIM(N.NOMBRE), '', 'N'
                FROM vSys_Padron_Nacional N
                WHERE N.IDENTIFICACION = @identificacion
            ) D
            ORDER BY D.prioridad";

        /// <summary>
        /// Obtiene nombre y correo del destinatario de un pago según su identificación.
        /// Retorna Result nulo cuando la identificación no existe en el sistema.
        /// </summary>
        public ErrorDto<AfiBeneDestinatario?> Destinatario_Obtener(int CodCliente, string? Identificacion)
        {
            var identificacion = (Identificacion ?? string.Empty).Replace("-", string.Empty).Trim();
            if (identificacion.Length == 0)
            {
                return new ErrorDto<AfiBeneDestinatario?> { Code = 0, Description = "Ok" };
            }

            var result = DbHelper.WithConn(CreatePortalDb(), CodCliente, connection =>
                connection.QueryFirstOrDefault<AfiBeneDestinatario>(SqlDestinatario, new { identificacion }));

            return new ErrorDto<AfiBeneDestinatario?>
            {
                Code = result.Code,
                Description = result.Description,
                Result = result.Result
            };
        }

        /// <summary>
        /// Obtiene la lista de proyecciones de pago del beneficio del socio.
        /// </summary>
        public ErrorDto<List<AfiBenePagoProyecta>> AfiBeneficioIntegralProyeccionPago_Obtener(int CodCliente, string Cedula, string Cod_Beneficio, int Consec)
        {
            const string sql = @"SELECT * FROM AFI_BENE_PAGO_PROYECTA
                                  WHERE cedula = @cedula AND cod_beneficio = @codBeneficio AND consec = @consec
                                  ORDER BY FECHA_VENCE ASC";

            var result = DbHelper.WithConn(CreatePortalDb(), CodCliente, connection =>
                connection.Query<AfiBenePagoProyecta>(sql, new { cedula = Cedula, codBeneficio = Cod_Beneficio, consec = Consec }).ToList());

            return new ErrorDto<List<AfiBenePagoProyecta>>
            {
                Code = result.Code,
                Description = result.Description,
                Result = result.Result ?? new List<AfiBenePagoProyecta>()
            };
        }
    }
}
