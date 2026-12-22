using FluentValidation;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.Application.Services;

/// <summary>
/// Caso de uso de la edición manual de un ítem del catálogo (RF-05). Vive aparte de <see cref="ProveedorService"/>
/// porque es una responsabilidad propia, con sus propias dependencias (SRP).
/// </summary>
public class EdicionItemCatalogoService : IEdicionItemCatalogoService
{
    private readonly ICatalogoProveedorQueryService _catalogoQueryService;
    private readonly IRepository<Articulo> _articuloRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IValidator<ActualizarItemCatalogoDto> _validator;
    private readonly IConfiguracionComercialService _configuracionComercial;

    public EdicionItemCatalogoService(
        ICatalogoProveedorQueryService catalogoQueryService,
        IRepository<Articulo> articuloRepository,
        IUnitOfWork unitOfWork,
        IValidator<ActualizarItemCatalogoDto> validator,
        IConfiguracionComercialService configuracionComercial)
    {
        _catalogoQueryService = catalogoQueryService ?? throw new ArgumentNullException(nameof(catalogoQueryService));
        _articuloRepository = articuloRepository ?? throw new ArgumentNullException(nameof(articuloRepository));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _configuracionComercial = configuracionComercial ?? throw new ArgumentNullException(nameof(configuracionComercial));
    }

    public async Task ActualizarAsync(ActualizarItemCatalogoDto dto, CancellationToken cancellationToken = default)
    {
        await _validator.ValidateAndThrowAsync(dto, cancellationToken);

        // Política global de redondeo del precio (D-38), leída antes de modificar nada.
        var redondeo = await _configuracionComercial.ObtenerRedondeoPrecioAsync(cancellationToken);

        var item = await _catalogoQueryService.ObtenerPorIdAsync(dto.IdCatalogoProveedor, cancellationToken)
            ?? throw new DomainException($"No se encontró el ítem de catálogo con ID {dto.IdCatalogoProveedor}.");

        try
        {
            item.Editar(dto.Descripcion, dto.CostoReposicion, dto.CodigoBarras, dto.MarcaProveedor);
            await PropagarCostoAsync(item, redondeo, cancellationToken);

            // Un solo guardado: ítem, artículos y presentaciones quedan juntos o no queda nada (ACID).
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // La pantalla comparte el DbContext: lo modificado no puede guardarse con la próxima operación.
            _unitOfWork.DescartarCambios();
            throw;
        }
    }

    private async Task PropagarCostoAsync(CatalogoProveedor item, RedondeoPrecioEnum redondeo, CancellationToken cancellationToken)
    {
        // Solo la fuente principal fija el costo de un artículo (A-2).
        var articulos = await _articuloRepository.FindAsync(
            a => a.IdCatalogoProveedor == item.Id,
            includeDeleted: false,
            cancellationToken);

        foreach (var articulo in articulos.Where(a => a.CostoReposicion != item.CostoReposicion))
        {
            articulo.ActualizarCostoYRecalcularPrecio(item.CostoReposicion, redondeo);
            await _articuloRepository.UpdateAsync(articulo, cancellationToken);

            var presentaciones = await _articuloRepository.FindAsync(
                a => a.IdArticuloOrigen == articulo.Id,
                includeDeleted: false,
                cancellationToken);
            foreach (var presentacion in presentaciones)
            {
                presentacion.RecalcularCostoDesdeOrigen(articulo.CostoReposicion, redondeo);
                await _articuloRepository.UpdateAsync(presentacion, cancellationToken);
            }
        }
    }
}
