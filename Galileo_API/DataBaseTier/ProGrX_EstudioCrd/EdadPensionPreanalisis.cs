namespace Galileo_API.DataBaseTier.ProGrX_EstudioCrd;

/// <summary>Parámetros 01 y 02 del estudio. El plazo debe vencer a más tardar el día de la pensión.</summary>
public readonly record struct EdadPensionPreanalisis(int Hombres, int Mujeres)
{
    public static bool Exenta(string garantia) => garantia.Trim().ToUpperInvariant() is "A" or "E";

    // Cero impide otorgar el crédito. Null indica que no se configuró una edad límite.
    public int? MesesDisponibles(DateTime nacimiento, DateTime referencia, string sexo)
    {
        var edad = string.Equals(sexo.Trim(), "F", StringComparison.OrdinalIgnoreCase) ? Mujeres : Hombres;
        if (edad <= 0) return null;

        var pension = nacimiento.Date.AddYears(edad);
        var meses = (pension.Year - referencia.Year) * 12 + pension.Month - referencia.Month;
        if (meses <= 0) return 0;
        return referencia.Date.AddMonths(meses) > pension ? meses - 1 : meses;
    }
}
