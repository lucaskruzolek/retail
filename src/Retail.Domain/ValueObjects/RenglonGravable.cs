using Retail.Domain.Enums;

namespace Retail.Domain.ValueObjects;

/// <summary>
/// Entrada del desglose de IVA: el subtotal final (IVA incluido) de un renglón de venta y su tratamiento fiscal
/// (Módulo 5.2, FE-06).
/// </summary>
/// <param name="Tratamiento">Tratamiento del artículo frente al IVA.</param>
/// <param name="Subtotal">Importe final del renglón, IVA incluido.</param>
public readonly record struct RenglonGravable(TratamientoIvaEnum Tratamiento, decimal Subtotal);
