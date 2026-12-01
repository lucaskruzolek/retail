namespace Retail.Infrastructure.Facturas;

/// <summary>Una fila del bloque de totales de la factura en PDF.</summary>
internal sealed record FilaTotalFacturaPdf(string Etiqueta, string Importe, bool EsTotal);
