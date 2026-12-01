using Retail.Application.DTOs.Articulos;
using Retail.Application.DTOs.Ventas;

namespace Retail.Application.Interfaces.Services;

/// <summary>
/// Contrato para el Punto de Venta (POS), orquestación de cobros multimedio y descuento atómico de stock.
/// </summary>
public interface IVentaService
{
    Task<ArticuloVentaDto?> BuscarArticuloParaVentaAsync(string codigoOBusqueda, CancellationToken cancellationToken = default);

    Task<ArticuloVentaDto?> BuscarPorCodigoBarrasAsync(string codigoBarras, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ArticuloVentaDto>> BuscarPorTextoAsync(string termino, int limite = 15, CancellationToken cancellationToken = default);

    /// <summary>
    /// Compara el ticket con el catálogo antes de cobrar: precios que cambiaron, stock que no alcanza (con la
    /// cantidad a fraccionar si es una presentación) y artículos dados de baja. No modifica nada.
    /// </summary>
    /// <param name="items">Renglones del ticket.</param>
    /// <param name="idPresupuestoOrigen">
    /// Presupuesto del que viene el ticket, si lo hay: con uno vigente, el precio esperado de sus artículos es el
    /// pactado y no se informa como "precio actualizado".
    /// </param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    Task<VerificacionTicketDto> VerificarTicketAsync(
        IReadOnlyList<DetalleVentaDto> items,
        int? idPresupuestoOrigen = null,
        CancellationToken cancellationToken = default);

    Task<VentaResponseDto> RegistrarVentaAsync(CrearVentaDto dto, CancellationToken cancellationToken = default);

    Task<VentaResponseDto?> ObtenerVentaPorIdAsync(int idVenta, CancellationToken cancellationToken = default);

    /// <summary>
    /// Vuelve a imprimir el ticket de una venta con su estado fiscal actual (FE-23): una vez autorizado su comprobante,
    /// sale la factura con CAE y QR. Lo usa la Consola Fiscal después de un reintento.
    /// </summary>
    /// <exception cref="Domain.Exceptions.DomainException">La venta no existe.</exception>
    Task ReimprimirTicketAsync(int idVenta, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<VentaResponseDto>> ListarVentasTurnoAsync(int idTurno, CancellationToken cancellationToken = default);
}
