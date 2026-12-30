using Retail.Application.DTOs.Articulos;
using Retail.Application.DTOs.Compras;
using Retail.Application.DTOs.Ventas;

namespace Retail.Application.Interfaces.Persistence;

/// <summary>
/// Contrato especializado para consultas y paginación del catálogo de artículos con push-down a SQL Server (Ley 8).
/// </summary>
public interface IArticuloQueryService
{
    Task<ArticulosPaginadosDto> ObtenerArticulosPaginadosAsync(ConsultaArticulosDto consulta, CancellationToken cancellationToken = default);

    /// <summary>
    /// Artículo activo con ese código de barras exacto, o <c>null</c> (lector de códigos del POS).
    /// </summary>
    Task<ArticuloVentaDto?> ObtenerParaVentaPorCodigoBarrasAsync(string codigoBarras, CancellationToken cancellationToken = default);

    /// <summary>
    /// Hasta <paramref name="limite"/> artículos activos cuya descripción o código de barras contienen el término,
    /// ordenados por descripción. El filtro, el orden y el límite se resuelven en SQL Server.
    /// </summary>
    Task<IReadOnlyList<ArticuloVentaDto>> BuscarParaVentaAsync(string termino, int limite, CancellationToken cancellationToken = default);

    /// <summary>
    /// Hasta <paramref name="limite"/> artículos, activos o inactivos, para vincular un ítem del catálogo (RF-05). El
    /// que tiene exactamente el código buscado, principal o adicional, va primero. Sin término, los primeros por
    /// descripción.
    /// </summary>
    Task<IReadOnlyList<ArticuloVentaDto>> BuscarParaVincularAsync(string? termino, int limite, CancellationToken cancellationToken = default);

    /// <summary>
    /// Igual que <see cref="BuscarParaVentaAsync"/>, pero solo artículos comprables: excluye servicios y
    /// presentaciones derivadas, que reciben stock por fraccionamiento (RF-21). Solo devuelve los artículos vinculados
    /// al catálogo del proveedor indicado; el término también se busca en esos ítems del catálogo (descripción, código
    /// del proveedor y código de barras).
    /// </summary>
    Task<IReadOnlyList<ArticuloParaCompraDto>> BuscarParaCompraAsync(string termino, int idProveedor, int limite, CancellationToken cancellationToken = default);

    /// <summary>
    /// Artículos comprables que tienen alguno de los códigos de barras, como principal o adicional, indexados por el
    /// código pedido. Los códigos sin artículo no figuran.
    /// </summary>
    Task<IReadOnlyDictionary<string, ArticuloParaCompraDto>> ObtenerParaCompraPorCodigosAsync(IReadOnlyCollection<string> codigos, CancellationToken cancellationToken = default);

    /// <summary>
    /// Precio, stock y datos del origen de los artículos activos indicados. Los dados de baja no se devuelven.
    /// </summary>
    Task<IReadOnlyList<DisponibilidadArticuloDto>> ObtenerDisponibilidadAsync(IReadOnlyCollection<int> idsArticulos, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fuentes vigentes del artículo, principal y adicionales, ordenadas por costo (comparador de RF-28, A-19). El id
    /// desempata para que el orden sea estable. Los ítems dados de baja no se devuelven.
    /// </summary>
    Task<IReadOnlyList<FuenteArticuloDto>> ObtenerFuentesAsync(int idArticulo, CancellationToken cancellationToken = default);
}
