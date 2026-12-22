using Galileo.Models;
using Galileo.Models.Security;

namespace Galileo.BusinessLogic.Auth;

public static class MfaPolicy
{
    public static bool EsMetodoValido(string? metodo)
    {
        return string.Equals(metodo?.Trim(), "MAIL", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(metodo?.Trim(), "APP", StringComparison.OrdinalIgnoreCase);
    }

    public static bool CanEditIndividual(bool isPortalAdmin, bool globalEnabled)
    {
        return isPortalAdmin && !globalEnabled;
    }

    public static string MetodoConContingencia(string metodo, bool appHabilitada)
    {
        return !appHabilitada && string.Equals(metodo, "APP", StringComparison.OrdinalIgnoreCase)
            ? "MAIL" : metodo;
    }

    public static TfaData ApplyGlobal(TfaData user, ParametrosDto global)
    {
        if (global.TFA_IND == true)
        {
            user.tfa_ind = true;
            user.tfa_metodo = global.TFA_METODO ?? string.Empty;
        }

        return user;
    }
}
