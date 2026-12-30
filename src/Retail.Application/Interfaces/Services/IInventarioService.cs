using Retail.Application.DTOs.Articulos;
using Retail.Domain.Enums;

namespace Retail.Application.Interfaces.Services;

/// <summary>
/// Contrato para la administración del catálogo de artículos, stock, cálculo de markup y alertas de inventario.
/// </summary>
public interface IInventarioService
{
    Task<IReadOnlyList<ArticuloDto>> ListarArticulosAsync(CancellationToken cancellationToken = default);

    Task<ArticulosPaginadosDto> ListarArticulosPaginadosAsync(ConsultaArticulosDto consulta, CancellationToken cancellationToken = default);

    /// <summary>
    /// Artículos para vincular a un ítem del catálogo del proveedor (RF-05), por descripción, marca o código de barras.
    /// Devuelve como máximo los primeros 100; sin término, los primeros por descripción.
    /// </summary>
    Task<IReadOnlyList<ArticuloVentaDto>> BuscarArticulosParaVincularAsync(string? terminoBusqueda, CancellationToken cancellationToken = default);

    Task<ArticuloDto?> ObtenerPorIdAsync(int idArticulo, CancellationToken cancellationToken = default);

    Task<ArticuloDto?> ObtenerPorCodigoBarrasAsync(string codigoBarras, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fuentes del artículo ordenadas por costo, para la sección Fuentes del formulario (Track 4.3, A-19).
    /// </summary>
    Task<IReadOnlyList<FuenteArticuloDto>> ObtenerFuentesDeArticuloAsync(int idArticulo, CancellationToken cancellationToken = default);

    Task<ArticuloDto> CrearArticuloAsync(CrearArticuloDto dto, CancellationToken cancellationToken = default);

    Task<ArticuloDto> ActualizarArticuloAsync(ActualizarArticuloDto dto, CancellationToken cancellationToken = default);

    Task BajaArticuloAsync(int idArticulo, CancellationToken cancellationToken = default);

    /// <summary>
    /// Baja lógica (RF-06) de los artículos indicados, todos o ninguno. Un artículo de origen solo se puede dar de baja
    /// si todas sus presentaciones derivadas también están entre los indicados.
    /// </summary>
    /// <exception cref="Domain.Exceptions.DomainException">Algún artículo no existe o tiene presentaciones fuera del grupo.</exception>
    Task BajaArticulosAsync(IReadOnlyCollection<int> idsArticulos, CancellationToken cancellationToken = default);

    /// <summary>
    /// Asigna la categoría (y con ella el rubro) a los artículos indicados, en una única transacción (RF-04). Los
    /// identificadores que no corresponden a un artículo existente se ignoran.
    /// </summary>
    /// <exception cref="Domain.Exceptions.DomainException">La categoría no existe o fue dada de baja.</exception>
    Task CambiarCategoriaAsync(IReadOnlyCollection<int> idsArticulos, int idCategoria, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AlertaStockDto>> ObtenerAlertasStockMinimoAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Activa o desactiva las alertas de stock mínimo (RF-08) de los artículos indicados, en una única transacción. Los
    /// identificadores que no corresponden a un artículo activo se ignoran.
    /// </summary>
    Task CambiarAvisoStockBajoAsync(IReadOnlyCollection<int> idsArticulos, bool avisar, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marca como inactivos o reactiva (RF-06) los artículos indicados, en una única transacción. Los identificadores que
    /// no corresponden a un artículo existente se ignoran.
    /// </summary>
    Task CambiarEstadoActivoAsync(IReadOnlyCollection<int> idsArticulos, bool activo, CancellationToken cancellationToken = default);

    Task ActualizarCostoYPrecioAsync(int idArticulo, decimal nuevoCostoReposicion, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cambia el tratamiento de IVA de un artículo (FE-06) y lo propaga a sus presentaciones derivadas (FE-08). Una
    /// presentación derivada no puede cambiarlo por sí misma: se cambia en su origen.
    /// </summary>
    /// <exception cref="Domain.Exceptions.DomainException">El artículo no existe, es una presentación derivada o el tratamiento no es válido.</exception>
    Task CambiarTratamientoIvaAsync(int idArticulo, TratamientoIvaEnum tratamiento, CancellationToken cancellationToken = default);

    /// <summary>
    /// Crea una presentación derivada de un artículo de compra (RF-21).
    /// </summary>
    Task<ArticuloDto> CrearPresentacionAsync(CrearPresentacionDto dto, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fracciona unidades del origen en la presentación indicada, en una única transacción (RF-21).
    /// </summary>
    /// <returns>Las unidades que recibió la presentación.</returns>
    Task<int> FraccionarAsync(FraccionarDto dto, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CategoriaDto>> ListarCategoriasAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MarcaDto>> ListarMarcasAsync(CancellationToken cancellationToken = default);
}
