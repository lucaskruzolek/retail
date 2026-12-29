using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Liquidaciones;

/// <summary>Confirmación de una liquidación de cuenta corriente (RF-39).</summary>
public record class LiquidarCuentaDto
{
    public required int IdCliente { get; init; }

    public required int IdTurno { get; init; }

    public required int IdUsuario { get; init; }

    public required IReadOnlyList<int> IdsVentas { get; init; }

    /// <summary>Precios elegidos para toda la liquidación (LQ-04).</summary>
    public required ModoPrecioLiquidacionEnum ModoPrecio { get; init; }

    /// <summary>Total que vio el operador: si el servidor calcula otro, no guarda (LQ-12).</summary>
    public required decimal TotalVisto { get; init; }

    /// <summary>Importe a cobrar que vio el operador, ya descontado lo pagado a cuenta.</summary>
    public required decimal ACobrarVisto { get; init; }

    public required MedioPagoEnum MedioPago { get; init; }

    public string? Referencia { get; init; }

    public required bool Facturar { get; init; }

    public required bool Imprimir { get; init; }
}
