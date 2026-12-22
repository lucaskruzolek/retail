using Retail.Application.DTOs.Common;
using Retail.Application.DTOs.Fiscal;
using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Ventas;

/// <summary>
/// Comprobante de resultado tras registrar y persistir una venta.
/// </summary>
public record class VentaResponseDto
{
    public required int IdVenta { get; init; }
    public required int IdTurno { get; init; }
    public required int IdUsuario { get; init; }
    public int? IdCliente { get; init; }
    public string? ClienteNombre { get; init; }
    public int? IdPresupuestoOrigen { get; init; }
    public int? IdListaOrigen { get; init; }
    public required DateTime FechaHora { get; init; }
    public required decimal Subtotal { get; init; }
    public required decimal Descuento { get; init; }

    /// <summary>Tipo y valor del descuento general, si lo hubo.</summary>
    public DescuentoDto? DescuentoGeneral { get; init; }

    /// <summary>Suma de los descuentos de las líneas; <see cref="Subtotal"/> ya es neto de ellos (DC-11).</summary>
    public decimal DescuentoItems { get; init; }

    public required decimal Total { get; init; }
    public required IReadOnlyList<DetalleVentaDto> Items { get; init; }
    public required IReadOnlyList<PagoVentaDto> Pagos { get; init; }

    /// <summary>
    /// Datos fiscales del comprobante (FE-22), o nulo si la venta no tiene comprobante: facturación inactiva al cobrar
    /// (FE-31), total cero (FE-30) o venta anterior al módulo.
    /// </summary>
    public DatosFiscalesTicketDto? DatosFiscales { get; init; }
}
