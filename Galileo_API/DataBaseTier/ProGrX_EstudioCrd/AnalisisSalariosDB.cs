using Dapper;
using Galileo_API.Models.ProGrX_EstudioCrd;
using System.Data;
using System.Text.Json;

namespace Galileo_API.DataBaseTier.ProGrX_EstudioCrd;

/// <summary>Contrato con el procedimiento de análisis. La consulta solo usa el borrador del modal.</summary>
public static class AnalisisSalariosDB
{
    private const string Procedimiento = "dbo.spCrdPreaAnalisisSalarios";

    private static DynamicParameters Parametros(string expediente, List<FrmPreaEstudiov2SalarioDetalleDto> filas)
    {
        var parametros = new DynamicParameters();
        parametros.Add("@CodPreanalisis", expediente.Trim(), DbType.AnsiString);
        parametros.Add("@Meses", JsonSerializer.Serialize(filas), DbType.String, size: -1);
        return parametros;
    }

    public static AnalisisSalariosDto Consultar(IDbConnection connection, AnalisisSalariosRequest request)
    {
        var parametros = Parametros(request.cod_preanalisis, request.tabla_salarios);
        parametros.Add("@ComponenteId", request.componente_adicional_id, DbType.Int32);
        parametros.Add("@SalarioReferencia", request.salario_referencia, DbType.Decimal);
        var json = connection.QuerySingle<string>(Procedimiento, parametros, commandType: CommandType.StoredProcedure);
        return JsonSerializer.Deserialize<AnalisisSalariosDto>(json)
            ?? throw new DataException("No se obtuvo el análisis de salarios.");
    }

    public static void RegistrarEstadisticaRH(IDbConnection connection, IDbTransaction transaction,
        string expediente, List<FrmPreaEstudiov2SalarioDetalleDto> filas)
    {
        var parametros = Parametros(expediente, filas);
        parametros.Add("@GuardarRH", true, DbType.Boolean);
        connection.Execute(Procedimiento, parametros, transaction, commandType: CommandType.StoredProcedure);
    }
}
