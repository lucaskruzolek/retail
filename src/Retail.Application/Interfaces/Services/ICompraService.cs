using Retail.Application.DTOs.Compras;

namespace Retail.Application.Interfaces.Services;

/// <summary>
/// Contrato para el registro de compras a proveedores con recálculo automático de precios por markup (RF-19).
/// </summary>
public interface ICompraService
{
    Task<CompraResponseDto> RegistrarCompraAsync(CrearCompraDto dto, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CompraResponseDto>> ListarComprasAsync(CancellationToken cancellationToken = default);

    Task<CompraResponseDto?> ObtenerCompraPorIdAsync(int idCompra, CancellationToken cancellationToken = default);

    /// <summary>
    /// Busca en todo el catálogo del proveedor. Devuelve primero hasta <paramref name="limite"/> artículos comprables
    /// de la tienda y después hasta <paramref name="limite"/> ítems del catálogo que todavía no son artículos. Un
    /// término vacío devuelve una lista vacía.
    /// </summary>
    Task<IReadOnlyList<ResultadoBusquedaCompraDto>> BuscarArticulosAsync(string termino, int idProveedor, int limite = 15, CancellationToken cancellationToken = default);
}
