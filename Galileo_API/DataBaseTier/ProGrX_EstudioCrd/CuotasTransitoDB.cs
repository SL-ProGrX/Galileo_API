using Dapper;
using Galileo_API.Models.ProGrX_EstudioCrd;
using System.Data;

namespace Galileo_API.DataBaseTier.ProGrX_EstudioCrd;

public static class CuotasTransitoDB
{
    // SL-529: diferencia del estudio actual. Los importes liberados son cuotas mensuales.
    public static decimal Diferencia(decimal cuota, decimal refundiciones, decimal desembolsos,
        decimal creditosCancelados) =>
        Centimos(cuota) - Centimos(creditosCancelados) - Centimos(refundiciones) - Centimos(desembolsos);

    private static decimal Centimos(decimal monto) => decimal.Round(monto, 2, MidpointRounding.AwayFromZero);

    // La consulta jamás debe ejecutar la versión anterior del SP, que escribe aun al consultar.
    private const string TieneVistaPrevia = """
        EXISTS (SELECT 1 FROM sys.parameters
                WHERE object_id = OBJECT_ID(N'dbo.spCRDPreaCreditosTransito')
                  AND name = N'@VistaPrevia')
        """;

    public static (FrmPreaEstudiov2CreditosResponse Detalle, decimal Cancelados, decimal PorCobrar,
        decimal Fianza, bool IncluyeFianzas) Consultar(IDbConnection connection, string expediente)
    {
        const string sql = $"""
            IF {TieneVistaPrevia}
                EXEC dbo.spCRDPreaCreditosTransito @Expediente, 'I', 0, @VistaPrevia = 1;
            ELSE
            BEGIN
                SELECT ISNULL(CRD_TRANSITO_CANCELADOS, 0), ISNULL(CRD_TRANSITO_XCOBRAR, 0),
                       ISNULL(MONTO_FIANZA_CRUZADA, 0), CAST(0 AS bit)
                FROM dbo.CRD_PREA_PREANALISIS WHERE COD_PREANALISIS = @Expediente;
                SELECT ID_SOLICITUD, DETALLE, CUOTA, ESTADO, CAST(0 AS bit), CAST(0 AS bit)
                FROM dbo.CRD_PREA_DETALLE_CUOTAS_EN_TRANSITO WHERE COD_PREANALISIS = @Expediente;
            END
            """;
        using var datos = connection.QueryMultiple(sql, new { Expediente = expediente.Trim() });
        var totales = datos.ReadSingle<(decimal Cancelados, decimal PorCobrar, decimal Fianza, bool Regenerado)>();
        var detalle = new FrmPreaEstudiov2CreditosResponse
        {
            monto_fianza_cruzada = totales.Regenerado ? totales.Fianza : null
        };
        decimal fianzaEnDetalle = 0;
        foreach (var fila in datos.Read<(int Id, string? Detalle, decimal Cuota, string Estado, bool Automatica, bool EsFianza)>())
        {
            var item = new FrmPreaEstudiov2CreditoTransitoDto
            {
                id_solicitud = fila.Id,
                detalle = fila.Detalle ?? string.Empty,
                cuota = fila.Cuota,
                automatica = fila.Automatica
            };
            if (fila.Estado == "C")
                detalle.cancelados.Add(item);
            else if (fila.Estado == "A")
            {
                detalle.por_cobrar.Add(item);
                if (fila.EsFianza) fianzaEnDetalle += fila.Cuota;
            }
        }

        detalle.total_cancelados = detalle.cancelados.Sum(c => c.cuota);
        detalle.total_por_cobrar = detalle.por_cobrar.Sum(c => c.cuota);
        // En los históricos la fianza podía estar solamente en el total guardado.
        var incluye = totales.Fianza > 0 && totales.PorCobrar == detalle.total_por_cobrar
            - fianzaEnDetalle + totales.Fianza;
        return (detalle, totales.Cancelados, totales.PorCobrar, totales.Fianza, incluye);
    }

    // Modifica regenera los recibidos (R) dentro de su propia transacción.
    public static void ActualizarPendiente(IDbConnection connection, string expediente)
    {
        const string sql = $"""
            IF {TieneVistaPrevia}
                EXEC dbo.spCRDPreaCreditosTransito @Expediente, 'I', 0;
            """;
        connection.Execute(sql, new { Expediente = expediente });
    }

    public static void Eliminar(IDbConnection connection, string expediente, string? tipo, int? idSolicitud)
    {
        // El identificador de una fila calculada puede variar al abrir otro estudio.
        // Solo las cuotas manuales se pueden eliminar por fila o por grupo.
        const string sql = $"""
            IF {TieneVistaPrevia}
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM dbo.CRD_PREA_PREANALISIS WITH (UPDLOCK)
                               WHERE COD_PREANALISIS = @Expediente AND ESTADO IN ('R','P')
                                 AND ISNULL(INDICADOR_EDITABLE, 1) = 1 AND ISNULL(ID_SOLICITUD, 0) = 0)
                    THROW 50503, 'El expediente no permite modificar cuotas.', 1;
                DELETE FROM dbo.CRD_PREA_DETALLE_CUOTAS_EN_TRANSITO
                WHERE COD_PREANALISIS = @Expediente AND ISNULL(TIPO, '') <> 'A'
                  AND ((@Id IS NULL AND ESTADO = @Tipo) OR ID_SOLICITUD = @Id);
                IF @@ROWCOUNT = 0
                    THROW 50504, 'No hay cuotas manuales que se puedan eliminar.', 1;
                EXEC dbo.spCRDPreaCreditosTransito @Expediente, 'I', 0;
            END
            ELSE IF @Id IS NULL
                EXEC dbo.spCrdPreaEliminarCreditosCuotasCxC @Expediente, @Tipo;
            ELSE
                DELETE FROM dbo.CRD_PREA_DETALLE_CUOTAS_EN_TRANSITO
                WHERE COD_PREANALISIS = @Expediente AND ID_SOLICITUD = @Id;
            """;
        if (connection.State != ConnectionState.Open) connection.Open();
        using var transaccion = connection.BeginTransaction();
        connection.Execute(sql, new { Expediente = expediente.Trim(), Tipo = tipo, Id = idSolicitud }, transaccion);
        transaccion.Commit();
    }
}
