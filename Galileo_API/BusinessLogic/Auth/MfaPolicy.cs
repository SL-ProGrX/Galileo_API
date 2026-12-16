using Galileo.Models;
using Galileo.Models.Security;

namespace Galileo.BusinessLogic.Auth;

public static class MfaPolicy
{
    public static bool CanEditIndividual(bool isPortalAdmin, bool globalEnabled)
    {
        return isPortalAdmin && !globalEnabled;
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
