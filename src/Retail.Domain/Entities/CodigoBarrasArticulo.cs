using Retail.Domain.Common;

namespace Retail.Domain.Entities;

/// <summary>
/// Código de barras adicional de un artículo (RF-04): el mismo producto puede llegar con más de un código de fábrica.
/// El principal vive en <see cref="Articulo.CodigoBarras"/>. Es una entidad interna del agregado: se modifica solo con
/// <see cref="Articulo.ReemplazarCodigosAdicionales"/>.
/// </summary>
public class CodigoBarrasArticulo : BaseEntity
{
    private CodigoBarrasArticulo()
    {
    }

    internal CodigoBarrasArticulo(string codigo)
    {
        Codigo = codigo;
    }

    public int IdArticulo { get; private set; }

    public string Codigo { get; private set; } = string.Empty;
}
