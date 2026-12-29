using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Galileo_API.Models.ProGrX_RRHH;
using Xunit;

namespace Galileo_API.Tests;

public class RhProfesionesRequestTests
{
    [Theory]
    [InlineData("{\"codigo\":\"01\",\"activo\":true}", false)]
    [InlineData("{\"codigo\":\"01\",\"activo\":true,\"esNueva\":false}", false)]
    [InlineData("{\"codigo\":\"01\",\"activo\":true,\"esNueva\":true}", true)]
    public void EsNuevaConservaElValorEsperado(string json, bool esperado)
    {
        var request = JsonSerializer.Deserialize<RhCatProfesionGuardarRequest>(json)!;

        Assert.Equal(esperado, request.esNueva);
        Assert.True(Validator.TryValidateObject(request, new ValidationContext(request), [], true));
    }

    [Fact]
    public void EsNuevaNulaNoEsValida()
    {
        var request = JsonSerializer.Deserialize<RhCatProfesionGuardarRequest>(
            "{\"codigo\":\"01\",\"activo\":true,\"esNueva\":null}")!;

        Assert.False(Validator.TryValidateObject(request, new ValidationContext(request), [], true));
    }

    [Fact]
    public void ActivoSigueSiendoObligatorio()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<RhCatProfesionGuardarRequest>(
            "{\"codigo\":\"01\"}"));
    }
}
