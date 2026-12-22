namespace Retail.Infrastructure.Facturas;

/// <summary>Renglón de la factura ya formateado. <see cref="Alicuota"/> solo existe en la Factura A; <see cref="Bonificacion"/>, solo si la línea tuvo descuento.</summary>
internal sealed record RenglonFacturaPdf(
    string Descripcion,
    string Cantidad,
    string PrecioUnitario,
    string? Alicuota,
    string? Bonificacion,
    string Importe);
