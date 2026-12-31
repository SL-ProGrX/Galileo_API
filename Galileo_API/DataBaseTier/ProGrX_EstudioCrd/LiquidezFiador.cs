using Galileo_API.Models.ProGrX_EstudioCrd;

namespace Galileo_API.DataBaseTier.ProGrX_EstudioCrd;

/// <summary>Prorrateo del compromiso según sbAplicarFormulas de ProGrX.</summary>
public static class LiquidezFiador
{
    public static void Aplicar(ILiquidezPreanalisis resumen, int fiadores, decimal compromiso,
        decimal salarioMensual, decimal componente, decimal ingresoPrivado, decimal porcentajePrivado)
    {
        // No alterar la cuota, las fianzas previas ni el compromiso que se registra en el crédito.
        var totalLiquido = resumen.salario_liquido + ingresoPrivado * porcentajePrivado / 100m
            + resumen.refundiciones_cuota + resumen.desembolsos_cuota;
        var sinFianzas = totalLiquido - compromiso / Math.Max(1, fiadores);
        var conFianzas = sinFianzas - resumen.fianzas;
        var baseSinComponente = salarioMensual - componente;

        resumen.liquidez_sin_fianzas = Redondear(sinFianzas);
        resumen.liquidez_con_fianzas = Redondear(conFianzas);
        resumen.liquidez_sin_fianzas_comp = Redondear(sinFianzas + componente);
        resumen.liquidez_con_fianzas_comp = Redondear(conFianzas + componente);
        resumen.liquidez_sin_fianzas_porc = Porcentaje(resumen.liquidez_sin_fianzas, baseSinComponente);
        resumen.liquidez_con_fianzas_porc = Porcentaje(resumen.liquidez_con_fianzas, baseSinComponente);
        resumen.liquidez_sin_fianzas_comp_porc = Porcentaje(resumen.liquidez_sin_fianzas_comp, salarioMensual);
        resumen.liquidez_con_fianzas_comp_porc = Porcentaje(resumen.liquidez_con_fianzas_comp, salarioMensual);
    }

    private static decimal Redondear(decimal valor) => decimal.Round(valor, 2, MidpointRounding.AwayFromZero);

    private static decimal Porcentaje(decimal liquidez, decimal devengado) =>
        devengado > 0 ? Redondear(liquidez * 100m / devengado) : 0m;
}
