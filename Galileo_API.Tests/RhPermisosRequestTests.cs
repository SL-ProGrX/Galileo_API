using System.Text.Json;
using Galileo_API.DataBaseTier.ProGrX_RRHH;
using Galileo_API.Models.ProGrX_RRHH;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Galileo_API.Tests;

public class RhPermisosRequestTests
{
    [Fact]
    public void SolicitudSinHorasMaximasEsRechazada()
    {
        const string json = """
            { "codigo": "P", "activo": true, "requiereAutorizacion": false,
              "conGoceSalario": true, "esNueva": true }
            """;
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<RhCatPermisoGuardarRequest>(json));
    }

    [Fact]
    public void SolicitudCompletaConservaLosCamposDelPermiso()
    {
        const string json = """
            { "codigo": "P", "descripcion": "Permiso", "activo": true,
              "requiereAutorizacion": true, "horasMaximas": 8,
              "conGoceSalario": true, "esNueva": true }
            """;
        var request = JsonSerializer.Deserialize<RhCatPermisoGuardarRequest>(json)!;

        Assert.Equal(8, request.horasMaximas);
        Assert.True(request.conGoceSalario);
        Assert.True(request.requiereAutorizacion);
        Assert.True(request.esNueva);
    }

    [Fact]
    public void PermisoNuevoSinHorasMaximasSeRechaza()
    {
        var db = new FrmRHCatPermisosDB(new ConfigurationBuilder().Build());
        var resultado = db.Guardar(1, "PRUEBA", new RhCatPermisoGuardarRequest
        {
            codigo = "P",
            descripcion = "Permiso",
            horasMaximas = null,
            esNueva = true
        });

        Assert.True(resultado.Code < 0);
        Assert.Equal("Debe indicar las horas máximas del permiso.", resultado.Description);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void CodigoVacioNoSeGuardaNiSeElimina(string codigo)
    {
        var db = new FrmRHCatPermisosDB(new ConfigurationBuilder().Build());
        var guardado = db.Guardar(1, "PRUEBA", new RhCatPermisoGuardarRequest
        {
            codigo = codigo,
            descripcion = "Permiso",
            esNueva = true
        });
        var eliminado = db.Eliminar(1, "PRUEBA", codigo);

        Assert.True(guardado.Code < 0);
        Assert.True(eliminado.Code < 0);
    }
}
