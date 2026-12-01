using Retail.Application.DTOs.Ventas;

namespace Retail.App.Services;

/// <summary>
/// Lo que decidió el cajero en el modal de cobro (Módulo 5.5): los pagos imputados y las dos opciones del pie.
/// <see cref="Facturar"/> es siempre <c>false</c> si la facturación no está activa (VF-04).
/// </summary>
public sealed record ResultadoCobro(IReadOnlyList<PagoVentaDto> Pagos, bool ImprimirTicket, bool Facturar);
