using Retail.Domain.Enums;

namespace Retail.Domain.ValueObjects;

/// <summary>Renglón de una venta pendiente, con lo necesario para liquidarlo en cualquiera de los dos modos.</summary>
/// <param name="IdArticulo">Artículo vendido.</param>
/// <param name="Descripcion">Descripción actual del artículo.</param>
/// <param name="Cantidad">Cantidad vendida.</param>
/// <param name="PrecioOriginal">Precio unitario del día de la venta.</param>
/// <param name="Descuento">Descuento de la línea, o <c>null</c>.</param>
/// <param name="ImporteOriginal">Importe neto que se guardó en la venta para la línea.</param>
/// <param name="PrecioDeHoy">Precio de catálogo, o <c>null</c> si el artículo está dado de baja (LQ-09).</param>
/// <param name="TratamientoIva">Tratamiento de IVA guardado al vender (FE-07).</param>
public sealed record ArticuloALiquidar(
    int IdArticulo,
    string Descripcion,
    int Cantidad,
    decimal PrecioOriginal,
    DescuentoComercial? Descuento,
    decimal ImporteOriginal,
    decimal? PrecioDeHoy,
    TratamientoIvaEnum TratamientoIva);
