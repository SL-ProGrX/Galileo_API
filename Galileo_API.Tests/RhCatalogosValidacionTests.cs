using Galileo_API.DataBaseTier.ProGrX_RRHH;
using Galileo_API.Models.ProGrX_RRHH;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Galileo_API.Tests;

public class RhCatalogosValidacionTests
{
    private readonly IConfiguration _config = new ConfigurationBuilder().Build();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EliminarRechazaCodigoVacioEnAmbosCatalogos(string codigo)
    {
        var profesiones = new FrmRHCatProfesionesDB(_config).Eliminar(1, "PRUEBA", codigo);
        var incapacidades = new FrmRHCatIncapacidadesDB(_config).Eliminar(1, "PRUEBA", codigo);

        Assert.True(profesiones.Code < 0);
        Assert.Equal("Debe indicar el código de la profesión.", profesiones.Description);
        Assert.True(incapacidades.Code < 0);
        Assert.Equal("Debe indicar el código de la incapacidad.", incapacidades.Description);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IncapacidadRechazaDescripcionVacia(bool esNueva)
    {
        var resultado = new FrmRHCatIncapacidadesDB(_config).Guardar(1, "PRUEBA", new RhCatIncapacidadGuardarRequest
        {
            codigo = "01",
            descripcion = "  ",
            esNueva = esNueva
        });

        Assert.True(resultado.Code < 0);
        Assert.Equal("Debe indicar la descripción de la incapacidad.", resultado.Description);
    }
}
