using System.Data;
using Dapper;
using Galileo.DataBaseTier;
using Galileo.Models.ERROR;
using Galileo_API.Models.ProGrX_EstudioCrd;

namespace Galileo_API.DataBaseTier.ProGrX_EstudioCrd;

public partial class FrmPreaEstudiov2DB
{
    public ErrorDto<List<FrmPreaEstudiov2AvalistaDto>> Prea_frmPreaEstudiov2_Avalistas_Consultar(
        int codEmpresa, string expedientePadre)
    {
        try
        {
            using var connection = DbHelper.OpenConnection(_portalDb, codEmpresa);
            connection.Open();
            return DbHelper.CreateOkResponse(ConsultarAvalistas(connection, expedientePadre));
        }
        catch (Exception ex)
        {
            return DbHelper.CreateErrorResponse<List<FrmPreaEstudiov2AvalistaDto>>(ex.Message, -1, []);
        }
    }

    // Consultar el detalle guardado sin ejecutar la carga ni los recálculos de cada estudio.
    public static List<FrmPreaEstudiov2AvalistaDto> ConsultarAvalistas(IDbConnection connection, string expediente)
    {
        var padre = ObtenerExpedientePadre(expediente);
        if (string.IsNullOrWhiteSpace(padre)) return [];

        const string sql = """
            SELECT RTRIM(P.COD_PREANALISIS) AS cod_preanalisis,
                   LTRIM(RTRIM(P.CEDULA)) AS cedula,
                   COALESCE(NULLIF(LTRIM(RTRIM(P.NOMBRE)), ''), RTRIM(S.NOMBRE), '') AS nombre,
                   P.DEVENGADO_MES AS salario_devengado,
                   P.SALARIO_LIQUIDO AS salario_liquido,
                   COALESCE(P.FECHA_NACIMIENTO, S.FECHA_NAC) AS Nacimiento,
                   COALESCE(NULLIF(RTRIM(P.SEXO), ''), S.SEXO) AS Sexo,
                   P.FECHA_CREACION AS Creacion
            FROM dbo.CRD_PREA_PREANALISIS P
            LEFT JOIN dbo.SOCIOS S ON S.CEDULA = P.CEDULA
            WHERE P.COD_PREANALISIS_REF = @Padre AND P.TIPO_PREANALISIS = 'S'
              AND P.COD_PREANALISIS <> @Padre
            ORDER BY P.COD_PREANALISIS
            """;

        // Los datos de nacimiento se usan solo para el cálculo, no forman parte de la respuesta.
        var filas = connection.Query<FrmPreaEstudiov2AvalistaDto, PersonaCredito,
            (FrmPreaEstudiov2AvalistaDto, PersonaCredito?)>(
            sql, (avalista, persona) => (avalista, persona), new { Padre = padre }, splitOn: "Nacimiento").AsList();
        if (filas.Count == 0) return [];

        var parametros = ParametrosGlobales.Leer(connection);
        var pension = new EdadPensionPreanalisis(parametros.Entero("01"), parametros.Entero("02"));
        DateTime? fechaServidor = null;
        var avalistas = new List<FrmPreaEstudiov2AvalistaDto>(filas.Count);
        foreach (var (avalista, persona) in filas)
        {
            if (persona?.Nacimiento is DateTime nacimiento && !string.IsNullOrWhiteSpace(persona.Sexo))
            {
                var referencia = persona.Creacion ?? (fechaServidor ??= ObtenerFechaServidor(connection));
                avalista.plazo_pension_meses = pension.MesesDisponibles(nacimiento, referencia, persona.Sexo);
            }
            avalistas.Add(avalista);
        }
        return avalistas;
    }
}
