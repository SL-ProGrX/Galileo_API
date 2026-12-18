using System.Collections;
using System.Reflection;
using System.Security.Claims;
using Galileo.BusinessLogic.ProGrX_Beneficios;
using Galileo.Models.AF;
using Galileo.Models.ERROR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Galileo_API.Filters;

/// <summary>
/// Exige un permiso de Beneficios (AFI_BENE_GRUPOS_ROLES) para ejecutar la acción. El usuario sale del JWT,
/// nunca de los parámetros de la petición.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequierePermisoBeneficiosAttribute : TypeFilterAttribute
{
    public RequierePermisoBeneficiosAttribute(BenePermiso permiso) : base(typeof(RequierePermisoBeneficiosFilter))
    {
        Arguments = new object[] { permiso };
    }
}

public sealed class RequierePermisoBeneficiosFilter : IAsyncActionFilter
{
    private static readonly string[] NombresEmpresa = { "CodCliente", "CodEmpresa", "EmpresaId" };
    private const string NombreBeneficio = "cod_beneficio";

    private readonly BeneficiosPermisosBL _bl;
    private readonly BenePermiso _permiso;

    public RequierePermisoBeneficiosFilter(IConfiguration config, BenePermiso permiso)
    {
        _bl = new BeneficiosPermisosBL(config);
        _permiso = permiso;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var usuario = context.HttpContext.User.FindFirst(ClaimTypes.Name)?.Value
            ?? context.HttpContext.User.FindFirst("UserName")?.Value
            ?? string.Empty;

        var empresa = ObtenerEmpresa(context.ActionArguments);
        var resultado = empresa == null
            ? new ErrorDto { Code = -1, Description = BeneficiosPermisosBL.MensajeSinPermiso }
            : _bl.Validar(empresa.Value, usuario, _permiso, ObtenerCodBeneficio(context.ActionArguments));

        if (resultado.Code == 0)
        {
            await next();
            return;
        }

        context.Result = new ObjectResult(resultado);
    }

    /// <summary>Busca el código de empresa en los parámetros o en las propiedades del cuerpo.</summary>
    public static int? ObtenerEmpresa(IDictionary<string, object?> argumentos)
    {
        foreach (var nombre in NombresEmpresa)
        {
            var valor = Buscar(argumentos, nombre);
            if (valor != null && int.TryParse(Convert.ToString(valor, System.Globalization.CultureInfo.InvariantCulture), out var empresa))
            {
                return empresa;
            }
        }

        return null;
    }

    /// <summary>Busca el código de beneficio (texto) o su propiedad "item" cuando viene como lista desplegable.</summary>
    public static string? ObtenerCodBeneficio(IDictionary<string, object?> argumentos)
    {
        var valor = Buscar(argumentos, NombreBeneficio);
        if (valor is string texto)
        {
            return texto;
        }

        var item = valor?.GetType().GetProperty("item", BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)?.GetValue(valor);
        return item as string;
    }

    private static object? Buscar(IDictionary<string, object?> argumentos, string nombre)
    {
        foreach (var par in argumentos)
        {
            if (string.Equals(par.Key, nombre, StringComparison.OrdinalIgnoreCase) && par.Value != null)
            {
                return par.Value;
            }
        }

        foreach (var cuerpo in argumentos.Values.Select(ObjetoDelCuerpo).Where(c => c != null))
        {
            var propiedad = cuerpo!.GetType().GetProperty(nombre, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            var valor = propiedad?.GetValue(cuerpo);
            if (valor != null)
            {
                return valor;
            }
        }

        return null;
    }

    /// <summary>Devuelve el objeto del cuerpo; si es una lista, su primer elemento.</summary>
    private static object? ObjetoDelCuerpo(object? valor)
    {
        if (valor is string || valor == null)
        {
            return null;
        }

        if (valor is IEnumerable lista)
        {
            return lista.Cast<object?>().FirstOrDefault(e => e != null && e is not string && !e.GetType().IsPrimitive);
        }

        return valor.GetType().IsPrimitive ? null : valor;
    }
}
