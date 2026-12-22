using Retail.Application.DTOs.Common;

namespace Retail.Application.DTOs.Ventas;

/// <summary>
/// Parámetros para registrar y cobrar una venta atómica en mostrador (POS).
/// </summary>
public record class CrearVentaDto
{
    public required int IdTurno { get; init; }
    public required int IdUsuario { get; init; }
    public int? IdCliente { get; init; }
    public int? IdPresupuestoOrigen { get; init; }

    /// <summary>
    /// Lista de artículos de la que se cargó el ticket (RF-30). Solo se guarda como origen: la venta se cobra a precio
    /// de catálogo como cualquier otra (L-08). No puede combinarse con <see cref="IdPresupuestoOrigen"/>.
    /// </summary>
    public int? IdListaOrigen { get; init; }

    /// <summary>Descuento general de la compra, o <c>null</c> (RF-38). El importe lo calcula el servidor (DC-09).</summary>
    public DescuentoDto? Descuento { get; init; }
    public required IReadOnlyList<DetalleVentaDto> Items { get; init; }
    public required IReadOnlyList<PagoVentaDto> Pagos { get; init; }

    /// <summary>Si es <c>false</c>, el cobro no imprime el ticket (VF-04).</summary>
    public bool ImprimirTicket { get; init; } = true;

    /// <summary>
    /// Si es <c>false</c>, la venta se registra sin comprobante y sin validaciones fiscales (VF-06); se puede facturar
    /// después con <c>IFiscalService.FacturarVentaAsync</c>.
    /// </summary>
    public bool Facturar { get; init; } = true;
}
