using Galileo.DataBaseTier;
using Galileo_API.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Galileo_API.Filters;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequiereAccesoFormularioAttribute : TypeFilterAttribute
{
    public RequiereAccesoFormularioAttribute(string formulario)
        : base(typeof(RequiereAccesoFormularioFilter))
    {
        Arguments = [formulario];
    }
}

public interface IAccesoFormulario
{
    bool TieneAcceso(string usuario, int empresa, string formulario);
}

public sealed class AccesoFormulario(IConfiguration config) : IAccesoFormulario
{
    private readonly MenuDB _menu = new(config);

    public bool TieneAcceso(string usuario, int empresa, string formulario)
        => _menu.TieneAccesoFormulario(usuario, empresa, formulario);
}

public sealed class RequiereAccesoFormularioFilter(
    IAccesoFormulario acceso,
    string formulario) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var usuario = context.HttpContext.User.ObtenerUsuario();
        if (context.HttpContext.User.Identity?.IsAuthenticated != true ||
            context.HttpContext.Items["CodEmpresa"] is not int empresa || empresa <= 0 ||
            string.IsNullOrWhiteSpace(usuario) ||
            !acceso.TieneAcceso(usuario, empresa, formulario))
        {
            context.Result = new ForbidResult();
            return;
        }

        await next();
    }
}
