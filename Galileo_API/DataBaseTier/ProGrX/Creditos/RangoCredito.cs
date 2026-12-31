using Dapper;
using System.Data;

namespace Galileo_API.DataBaseTier.ProGrX.Creditos;

/// <summary>Condiciones del mismo tramo para Cálculo de la Operación y Estudio de Crédito.</summary>
public sealed class RangoCredito
{
    public int PlazoCatalogo { get; init; }
    public decimal Tasa { get; init; }
    public bool AsociadoActivo { get; init; }
    public int PlazoMembresia { get; init; }

    internal static RangoCredito Consultar(IDbConnection connection, string codigo, decimal monto,
        string destino, string garantia, string cedula)
    {
        // Sin membresía activa, fxCrdPlazoBonifica puede devolver el tramo de cero meses.
        const string sql = @"
            SELECT ISNULL(dbo.fxCrdCatalogoRango(@Codigo, @Monto, 'P', @Destino, @Garantia), 0) AS PlazoCatalogo,
                   ISNULL(dbo.fxCrdCatalogoRango(@Codigo, @Monto, 'I', @Destino, @Garantia), 0) AS Tasa,
                   S.AsociadoActivo,
                   CASE WHEN S.AsociadoActivo = 1 AND @Garantia <> ''
                        THEN ISNULL(dbo.fxCrdPlazoBonifica(@Cedula, @Garantia), 0)
                        ELSE 0 END AS PlazoMembresia
            FROM (SELECT CASE WHEN @Cedula <> '' AND EXISTS (
                              SELECT 1 FROM dbo.SOCIOS WHERE CEDULA = @Cedula AND ESTADOACTUAL = 'S'
                          ) THEN 1 ELSE 0 END AS AsociadoActivo) S";

        return connection.QuerySingle<RangoCredito>(sql, new
        {
            Codigo = codigo.Trim(),
            Monto = monto,
            Destino = destino?.Trim() ?? string.Empty,
            Garantia = garantia?.Trim() ?? string.Empty,
            Cedula = cedula?.Trim() ?? string.Empty
        });
    }

    // Un expediente nuevo todavía no tiene estado. El bono nunca amplía el plazo del catálogo.
    public int PlazoMaximo(bool esNuevo, string? estado = null, int? limiteEdad = null, int? limiteFondo = null)
    {
        var plazo = Math.Min(PlazoCatalogo, limiteEdad ?? PlazoCatalogo);
        if (limiteFondo.HasValue)
            plazo = Math.Min(plazo, limiteFondo.Value);
        if (AsociadoActivo && PlazoMembresia > 0 && (esNuevo || PermiteBonificacion(estado)))
            plazo = Math.Min(plazo, PlazoMembresia);
        return Math.Max(0, plazo);
    }

    internal static bool PermiteBonificacion(string? estado) =>
        estado?.Trim().ToUpperInvariant() is "R" or "P";
}
