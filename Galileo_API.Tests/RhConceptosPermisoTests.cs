using System.Security.Claims;
using Galileo_API.Controllers.ProGrX_RRHH;
using Galileo_API.Filters;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Galileo_API.Tests;

public class RhConceptosPermisoTests
{
    [Fact]
    public void ActualizarPersonasDeniegaAntesDeEjecutarSinPermiso()
    {
        var acceso = new AccesoFalso(false);
        var controlador = CrearControlador(acceso);

        var resultado = controlador.RH_Cat_Conceptos_Personas_Actualizar(12, "otro-usuario", null);

        Assert.IsType<ForbidResult>(resultado.Result);
        Assert.Equal((12, "usuario-token", 23, "frmRH_Cat_Conceptos", "btnActualiza_Personas"), acceso.Argumentos);
    }

    [Fact]
    public void ActualizarPersonasConPermisoContinuaALaValidacionDeDatos()
    {
        var controlador = CrearControlador(new AccesoFalso(true));

        var resultado = controlador.RH_Cat_Conceptos_Personas_Actualizar(12, "otro-usuario", null);

        Assert.Null(resultado.Result);
        Assert.NotNull(resultado.Value);
        Assert.Equal(-2, resultado.Value.Code);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ConsultaDevuelvePermisoDeLaSesion(bool permitido)
    {
        var acceso = new AccesoFalso(permitido);
        var controlador = CrearControlador(acceso);

        var resultado = controlador.RH_Cat_Conceptos_Personas_Permiso_Obtener(12);

        Assert.NotNull(resultado.Value);
        Assert.Equal(0, resultado.Value.Code);
        Assert.Equal(permitido, resultado.Value.Result);
        Assert.Equal((12, "usuario-token", 23, "frmRH_Cat_Conceptos", "btnActualiza_Personas"), acceso.Argumentos);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(13)]
    public void OperacionesDenieganEmpresaAusenteODiferente(int? empresaValidada)
    {
        var acceso = new AccesoFalso(true);
        var controlador = CrearControlador(acceso, empresaValidada);

        var consulta = controlador.RH_Cat_Conceptos_Personas_Permiso_Obtener(12);
        var actualizacion = controlador.RH_Cat_Conceptos_Personas_Actualizar(12, "otro-usuario", null);

        Assert.IsType<ForbidResult>(consulta.Result);
        Assert.IsType<ForbidResult>(actualizacion.Result);
        Assert.Null(acceso.Argumentos);
    }

    private static FrmRHCatConceptosController CrearControlador(IAccesoOpcion acceso, int? empresaValidada = 12)
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("UserName", "usuario-token")], "test"))
        };
        if (empresaValidada.HasValue)
            http.Items["CodEmpresa"] = empresaValidada.Value;

        return new FrmRHCatConceptosController(new ConfigurationBuilder().Build(), acceso)
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };
    }

    private sealed class AccesoFalso(bool permitido) : IAccesoOpcion
    {
        public (int, string, int, string, string)? Argumentos { get; private set; }

        public bool TieneAcceso(int empresa, string usuario, int modulo, string formulario, string opcion)
        {
            Argumentos = (empresa, usuario, modulo, formulario, opcion);
            return permitido;
        }
    }
}
