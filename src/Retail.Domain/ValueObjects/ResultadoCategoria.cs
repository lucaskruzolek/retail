namespace Retail.Domain.ValueObjects;

/// <summary>
/// Categoría del monotributo que corresponde a los ingresos de un comercio (Módulo 5.7, MM-07 modificada por MM-26).
/// </summary>
/// <param name="Letra">Categoría mínima cuyo tope admite los ingresos; <c>null</c> si superan el tope de la K.</param>
public sealed record ResultadoCategoria(char? Letra)
{
    /// <summary>Los ingresos superan el tope de la categoría K: el comercio queda excluido del régimen (art. 20, inc. a).</summary>
    public bool Excluido => Letra is null;
}
