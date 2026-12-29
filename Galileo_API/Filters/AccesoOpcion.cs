using Galileo.DataBaseTier;
using Galileo.Models.Security;

namespace Galileo_API.Filters;

public interface IAccesoOpcion
{
    bool TieneAcceso(int empresa, string usuario, int modulo, string formulario, string opcion);
}

public sealed class AccesoOpcion(IConfiguration config) : IAccesoOpcion
{
    private readonly MSecurityMainDb _seguridad = new(config);

    public bool TieneAcceso(int empresa, string usuario, int modulo, string formulario, string opcion)
    {
        return empresa > 0 && !string.IsNullOrWhiteSpace(usuario) &&
            _seguridad.Derecho(new ParametrosAccesoDto
            {
                EmpresaId = empresa,
                Usuario = usuario,
                Modulo = modulo,
                FormName = formulario,
                Boton = opcion
            }) != 0;
    }
}
