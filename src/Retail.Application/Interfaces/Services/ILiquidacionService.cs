using Retail.Application.DTOs.Liquidaciones;

namespace Retail.Application.Interfaces.Services;

/// <summary>
/// Liquidación de cuenta corriente (Módulo 5.10, RF-39): cancela varias ventas de un cliente en una sola operación, al
/// precio original o al de hoy, y emite una única factura.
/// </summary>
public interface ILiquidacionService
{
    /// <summary>Ventas pendientes del cliente con sus importes en ambos modos, y lo que ya pagó a cuenta.</summary>
    /// <exception cref="Domain.Exceptions.DomainException">El cliente no existe.</exception>
    Task<CuentaPendienteDto> ObtenerPendientesAsync(int idCliente, CancellationToken cancellationToken = default);

    /// <summary>
    /// Registra la liquidación, el ajuste del saldo, la cobranza, la caja y el comprobante en una transacción, y después
    /// emite la factura. Si ARCA falla, el cobro queda hecho y el comprobante pasa a la Consola Fiscal (RF-17).
    /// </summary>
    /// <exception cref="Domain.Exceptions.DomainException">
    /// Los importes cambiaron desde que se consultaron (LQ-12), una venta ya no está pendiente o falta un dato fiscal.
    /// </exception>
    /// <exception cref="Domain.Exceptions.CajaCerradaException">El turno no está abierto.</exception>
    /// <exception cref="Domain.Exceptions.TurnoAjenoException">El turno es de otra persona (MT-14).</exception>
    Task<LiquidacionDto> LiquidarAsync(LiquidarCuentaDto dto, CancellationToken cancellationToken = default);

    /// <summary>Liquidaciones anteriores del cliente.</summary>
    Task<IReadOnlyList<LiquidacionFilaDto>> ListarAsync(int idCliente, CancellationToken cancellationToken = default);

    /// <summary>Vuelve a imprimir una liquidación. Con la factura autorizada, el ticket sale con CAE y QR.</summary>
    Task ReimprimirAsync(int idLiquidacion, CancellationToken cancellationToken = default);
}
