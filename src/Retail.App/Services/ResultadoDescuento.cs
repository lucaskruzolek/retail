using Retail.Application.DTOs.Common;

namespace Retail.App.Services;

/// <summary>
/// Lo que decidió el usuario en el diálogo de descuento. Un <see cref="Descuento"/> nulo significa "quitar el descuento";
/// cancelar no produce resultado.
/// </summary>
public sealed record ResultadoDescuento(DescuentoDto? Descuento);
