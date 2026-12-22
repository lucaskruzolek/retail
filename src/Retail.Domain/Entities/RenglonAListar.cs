using Retail.Domain.ValueObjects;

namespace Retail.Domain.Entities;

/// <summary>
/// Dato de entrada de <see cref="ListaArticulos"/>: un artículo con su cantidad y, opcionalmente, el descuento de la
/// línea (DC-10: la lista guarda tipo y valor, nunca el importe).
/// </summary>
/// <param name="IdArticulo">Identificador del artículo.</param>
/// <param name="Cantidad">Cantidad; al menos 1.</param>
/// <param name="Descuento">Descuento de la línea, o <c>null</c>.</param>
public readonly record struct RenglonAListar(int IdArticulo, int Cantidad, DescuentoComercial? Descuento = null);
