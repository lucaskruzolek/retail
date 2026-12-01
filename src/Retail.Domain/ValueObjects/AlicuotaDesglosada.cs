using Retail.Domain.Enums;

namespace Retail.Domain.ValueObjects;

/// <summary>Una fila del detalle de alícuotas de un comprobante: base imponible e IVA de un tratamiento gravado.</summary>
/// <param name="Tratamiento">Tratamiento gravado (nunca exento: ARCA lo informa aparte).</param>
/// <param name="BaseImponible">Neto gravado de esa alícuota.</param>
/// <param name="Importe">IVA de esa alícuota.</param>
public sealed record AlicuotaDesglosada(TratamientoIvaEnum Tratamiento, decimal BaseImponible, decimal Importe);
