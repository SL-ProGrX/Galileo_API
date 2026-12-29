using System.Security.Claims;
using System.Reflection;
using Galileo.DataBaseTier;
using Microsoft.Extensions.Configuration;
using Microsoft.Data.SqlClient;
using Galileo_API.Controllers.ProGrX_RRHH;
using Microsoft.AspNetCore.Authorization;
using Galileo_API.Filters;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Xunit;

namespace Galileo_API.Tests;

public class RequiereAccesoFormularioTests
{
    [Theory]
    [InlineData(typeof(FrmRHCatConceptosController), "frmRH_Cat_Conceptos")]
    [InlineData(typeof(FrmRHCatEntidadesController), "frmRH_Cat_Entidades")]
    [InlineData(typeof(FrmRHCatProfesionesController), "frmRH_Cat_Profesiones")]
    public void ControladoresDeRrhhExigenElFormularioCorrecto(Type controlador, string formulario)
    {
        var filtro = controlador.GetCustomAttribute<RequiereAccesoFormularioAttribute>();
        Assert.NotNull(filtro);
        Assert.Equal(formulario, Assert.Single(filtro.Arguments!));

        var acciones = controlador.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(metodo => metodo.GetCustomAttributes<HttpMethodAttribute>().Any())
            .ToArray();
        Assert.NotEmpty(acciones);
        Assert.All(acciones, accion => Assert.True(
            controlador.IsDefined(typeof(AuthorizeAttribute), true) ||
            accion.IsDefined(typeof(AuthorizeAttribute), true)));
    }

    [Fact]
    public void ConfiguracionDeConexionInvalidaNoSeOcultaComoFaltaDePermiso()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnString"] = "cadena-no-valida"
            })
            .Build();
        var menu = new MenuDB(config);

        Assert.Throws<ArgumentException>(() =>
            menu.TieneAccesoFormulario("usuario", 1, "frmRH_Cat_Conceptos"));
    }

    [Fact]
    public async Task AutorizaConLaEmpresaValidadaYElUsuarioDelToken()
    {
        var acceso = new AccesoFalso(true);
        var contexto = CrearContexto("usuario-token", 12);
        var ejecutado = false;
        var filtro = new RequiereAccesoFormularioFilter(acceso, "frmPrueba");

        await filtro.OnActionExecutionAsync(contexto, () =>
        {
            ejecutado = true;
            return Task.FromResult(new ActionExecutedContext(contexto, [], new object()));
        });

        Assert.True(ejecutado);
        Assert.Equal(("usuario-token", 12, "frmPrueba"), acceso.Argumentos);
    }

    [Fact]
    public async Task FalloDeConexionSqlSePropagaSinEjecutarLaAccion()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnString"] =
                    "Server=127.0.0.1,1;Database=prueba;User ID=prueba;Password=prueba;" +
                    "Encrypt=False;Connect Timeout=1;ConnectRetryCount=0"
            })
            .Build();
        var contexto = CrearContexto("usuario-token", 12);
        var ejecutado = false;
        var filtro = new RequiereAccesoFormularioFilter(new AccesoFormulario(config), "frmPrueba");

        await Assert.ThrowsAsync<SqlException>(() =>
            filtro.OnActionExecutionAsync(contexto, () =>
            {
                ejecutado = true;
                return Task.FromResult(new ActionExecutedContext(contexto, [], new object()));
            }));

        Assert.False(ejecutado);
        Assert.Null(contexto.Result);
    }

    [Theory]
    [InlineData(null, 12, true)]
    [InlineData("usuario", null, true)]
    [InlineData("usuario", 12, false)]
    public async Task DeniegaSiFaltaIdentidadEmpresaValidadaOPermiso(
        string? usuario, int? empresa, bool permitido)
    {
        var acceso = new AccesoFalso(permitido);
        var contexto = CrearContexto(usuario, empresa);
        var ejecutado = false;
        var filtro = new RequiereAccesoFormularioFilter(acceso, "frmPrueba");

        await filtro.OnActionExecutionAsync(contexto, () =>
        {
            ejecutado = true;
            return Task.FromResult(new ActionExecutedContext(contexto, [], new object()));
        });

        Assert.False(ejecutado);
        Assert.IsType<ForbidResult>(contexto.Result);
    }

    private static ActionExecutingContext CrearContexto(string? usuario, int? empresa)
    {
        var http = new DefaultHttpContext();
        if (usuario != null)
            http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("UserName", usuario)], "test"));
        if (empresa.HasValue)
            http.Items["CodEmpresa"] = empresa.Value;

        var accion = new ActionContext(http, new RouteData(), new ActionDescriptor());
        return new ActionExecutingContext(accion, [], new Dictionary<string, object?>
        {
            ["codEmpresa"] = 999,
            ["usuario"] = "usuario-enviado"
        }, new object());
    }

    private sealed class AccesoFalso(bool permitido) : IAccesoFormulario
    {
        public (string, int, string)? Argumentos { get; private set; }

        public bool TieneAcceso(string usuario, int empresa, string formulario)
        {
            Argumentos = (usuario, empresa, formulario);
            return permitido;
        }
    }
}
