namespace Retail.Application.DTOs.Liquidaciones;

/// <summary>Lo que un cliente tiene para liquidar, con los importes en los dos modos de precio (LQ-05).</summary>
public record class CuentaPendienteDto
{
    public required int IdCliente { get; init; }

    public required string ClienteNombre { get; init; }

    public required decimal Saldo { get; init; }

    /// <summary>Pagos anteriores que todavía no se aplicaron a ninguna venta (LQ-15).</summary>
    public required decimal ACuenta { get; init; }

    public required IReadOnlyList<VentaPendienteDto> Ventas { get; init; }

    /// <summary>El comercio tiene la facturación activa: se puede emitir la factura única.</summary>
    public required bool PuedeFacturar { get; init; }

    /// <summary>Valor inicial del check Facturar.</summary>
    public required bool SugerirFacturar { get; init; }
}
