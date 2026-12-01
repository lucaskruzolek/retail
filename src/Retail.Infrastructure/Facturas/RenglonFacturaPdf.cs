namespace Retail.Infrastructure.Facturas;

/// <summary>Renglón de la factura ya formateado. <see cref="Alicuota"/> solo existe en la Factura A.</summary>
internal sealed record RenglonFacturaPdf(
    string Codigo,
    string Descripcion,
    string Cantidad,
    string PrecioUnitario,
    string? Alicuota,
    string Importe);
