using Dapper;
using Galileo_API.Models.ProGrX_EstudioCrd;
using System.Data;

namespace Galileo_API.DataBaseTier.ProGrX_EstudioCrd;

public static class RefundicionesPreaDB
{
    public static FrmPreaEstudiov2RefundicionesResponse Consultar(
        IDbConnection connection, string expediente, string garantia,
        DateTime? fechaFormaliza, IDbTransaction? transaction = null)
    {
        var fecha = fechaFormaliza?.Date ?? connection.QuerySingle<DateTime>(
            "SELECT CAST(dbo.MyGetdate() AS DATE)", transaction: transaction);
        var filas = connection.Query<FrmPreaEstudiov2RefundicionDto>(
            "EXEC dbo.spCrdPreaConsultaRefundicionesPreanalisis @Expediente, @Fecha, @Garantia",
            new { Expediente = expediente.Trim(), Fecha = fecha, Garantia = garantia?.Trim() ?? string.Empty },
            transaction).AsList();

        var resultado = new FrmPreaEstudiov2RefundicionesResponse { refundiciones = filas, fecha_servidor = fecha };
        foreach (var fila in filas)
        {
            // Una marca anterior al cambio de garantía no habilita el saldo ni la cuota.
            if (fila.NO_BLOQUEO != 0)
                fila.Aplica = false;

            if (fila.Apl_Mora)
                resultado.total_mora += fila.Cargos + fila.Mora_principal + fila.Mora_intereses;
            else if (fila.Aplica)
            {
                resultado.total_refunde += fila.saldo;
                resultado.total_cuotas += fila.cuota;
            }
        }
        return resultado;
    }

    // Al cambiar la garantía desde otra pestaña, el resumen puede conservar importes de la anterior.
    public static void ValidarResumen(IDbConnection connection, FrmPreaEstudiov2GuardarRequest request)
    {
        if (request.refundiciones == 0 && request.refundiciones_cuota == 0 && request.refundiciones_mora == 0)
            return;

        var actual = Consultar(connection, request.cod_preanalisis, request.garantia, null);
        if (actual.total_refunde != request.refundiciones || actual.total_cuotas != request.refundiciones_cuota
            || actual.total_mora != request.refundiciones_mora)
            throw new InvalidOperationException("Las refundiciones cambiaron. Abra la pestaña Refundiciones, revise los montos y vuelva a guardar.");
    }

    // La selección masiva solo cambia Aplica. Un valor nulo conserva la mora de cada fila.
    public static FrmPreaEstudiov2RefundicionesResponse GuardarSeleccion(
        IDbConnection connection, FrmPreaEstudiov2RefundicionesSeleccionRequest request,
        string garantia, bool? aplicarMora)
    {
        var expediente = request.cod_preanalisis.Trim();
        var operaciones = request.operaciones.Distinct().ToArray();
        if (operaciones.Length == 0 || operaciones.Any(id => id <= 0) || (aplicarMora.HasValue && operaciones.Length != 1))
            throw new InvalidOperationException("Indique las operaciones que desea actualizar.");

        if (connection.State != ConnectionState.Open)
            connection.Open();
        using var transaction = connection.BeginTransaction();
        var guardada = GarantiaEditable(connection, transaction, expediente, garantia);
        var actual = Consultar(connection, expediente, guardada, request.fecha_formaliza, transaction);
        var permitidas = actual.refundiciones
            .Where(f => f.NO_BLOQUEO == 0 || (aplicarMora.HasValue && !request.aplica))
            .Select(f => f.id_solicitud).ToHashSet();
        if (!operaciones.All(permitidas.Contains))
            throw new InvalidOperationException("La garantía no permite esta selección. Revise las operaciones y aplique solo la mora donde corresponda.");

        const string sql = """
            UPDATE dbo.CRD_PREA_REFUNDICIONES
            SET APLICA = @Aplica, APL_MORA = COALESCE(@AplicarMora, APL_MORA)
            WHERE COD_PREANALISIS = @Expediente AND ID_SOLICITUD IN @Operaciones
            """;
        connection.Execute(sql, new
        {
            Expediente = expediente, Operaciones = operaciones, Aplica = request.aplica, AplicarMora = aplicarMora
        }, transaction);

        var resultado = Consultar(connection, expediente, guardada, actual.fecha_servidor, transaction);
        var confirmadas = resultado.refundiciones
            .Where(f => f.Aplica == request.aplica && (!aplicarMora.HasValue || f.Apl_Mora == aplicarMora.Value))
            .Select(f => f.id_solicitud).ToHashSet();
        if (!operaciones.All(confirmadas.Contains))
            throw new InvalidOperationException("No se pudo guardar la selección completa de refundiciones.");

        transaction.Commit();
        return resultado;
    }

    private static string GarantiaEditable(
        IDbConnection connection, IDbTransaction transaction, string expediente, string garantia)
    {
        const string sql = """
            SELECT GARANTIA FROM dbo.CRD_PREA_PREANALISIS WITH (UPDLOCK)
            WHERE COD_PREANALISIS = @Expediente AND ESTADO NOT IN ('A', 'D', 'B')
              AND (INDICADOR_EDITABLE = 1 OR COD_ESTADO_V2 = 'RECI'
                OR (ISNULL(COD_ESTADO_V2, '') = '' AND ESTADO IN ('R', 'P')))
            """;
        var guardada = connection.QuerySingleOrDefault<string>(sql, new { Expediente = expediente }, transaction)?.Trim();
        if (string.IsNullOrEmpty(guardada))
            throw new InvalidOperationException("El expediente no permite modificar refundiciones.");
        if (!string.IsNullOrWhiteSpace(garantia) && !guardada.Equals(garantia.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("La garantía cambió. Guarde el estudio y vuelva a consultar las refundiciones.");
        return guardada;
    }
}
