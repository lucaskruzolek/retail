using FluentValidation;
using Retail.Application.DTOs.Articulos;
using Retail.Application.Validators.Common;

namespace Retail.Application.Validators.Articulos;

/// <summary>
/// Validador declarativo de reglas de negocio para la modificación de artículos o servicios existentes (RF-04).
/// </summary>
public class ActualizarArticuloValidator : AbstractValidator<ActualizarArticuloDto>
{
    public ActualizarArticuloValidator()
    {
        RuleFor(x => x.IdArticulo)
            .GreaterThan(0).WithMessage("El identificador del artículo debe ser mayor a cero.");

        RuleFor(x => x.Descripcion)
            .NotEmpty().WithMessage("La descripción del artículo es obligatoria.")
            .MaximumLength(200).WithMessage("La descripción no puede exceder los 200 caracteres.");

        RuleFor(x => x.IdCategoria)
            .GreaterThan(0)
            .When(x => x.IdCategoria.HasValue)
            .WithMessage("Debe seleccionar una categoría válida.");

        RuleFor(x => x.IdMarca)
            .GreaterThan(0)
            .When(x => x.IdMarca.HasValue)
            .WithMessage("Debe seleccionar una marca válida.");

        RuleFor(x => x.CostoReposicion)
            .GreaterThanOrEqualTo(0m).WithMessage("El costo de reposición no puede ser negativo.");

        RuleFor(x => x.PorcentajeGanancia)
            .GreaterThanOrEqualTo(0m).WithMessage("El porcentaje de ganancia no puede ser negativo.");

        // Un servicio fija su precio a mano (su costo no es calculable); un producto lo deriva del costo y el markup.
        RuleFor(x => x.PrecioVenta)
            .NotNull().WithMessage("Un servicio necesita un precio de venta.")
            .GreaterThan(0m).WithMessage("El precio de venta de un servicio debe ser mayor a cero.")
            .When(x => x.EsServicio);

        RuleFor(x => x.PrecioVenta)
            .Null().WithMessage("El precio de un producto se calcula desde su costo: solo un servicio admite precio manual.")
            .When(x => !x.EsServicio);

        When(x => !string.IsNullOrWhiteSpace(x.CodigoBarras), () =>
        {
            RuleFor(x => x.CodigoBarras)
                .CodigoDeArticulo();
        });

        RuleForEach(x => x.CodigosAdicionales)
            .CodigoDeArticulo();

        When(x => !x.EsServicio, () =>
        {
            RuleFor(x => x.StockActual)
                .GreaterThanOrEqualTo(0).WithMessage("El stock actual no puede ser negativo.");

            RuleFor(x => x.StockMinimo)
                .GreaterThanOrEqualTo(0).WithMessage("El stock mínimo no puede ser negativo.");
        });

        // Fuentes del formulario (Track 4.3, A-19): el estado deseado tiene que ser coherente antes de compararlo.
        RuleForEach(x => x.IdsFuentes)
            .GreaterThan(0).WithMessage("Las fuentes deben ser ítems de catálogo válidos.");

        RuleFor(x => x.IdsFuentes)
            .Must(ids => ids.Distinct().Count() == ids.Count)
            .WithMessage("Una fuente no puede figurar dos veces en el artículo.");

        RuleFor(x => x.IdCatalogoProveedor)
            .Must((dto, idPrincipal) => dto.IdsFuentes.Contains(idPrincipal!.Value))
            .When(x => x.IdCatalogoProveedor.HasValue)
            .WithMessage("La fuente principal debe estar entre las fuentes del artículo.");

        // Un servicio (fotocopias, anillados: RF-04) no se compra a un proveedor, así que no tiene fuentes. El dominio
        // rechaza vincularlo, pero no conoce las fuentes que ya tuviera: esta regla cubre ese caso.
        RuleFor(x => x.IdsFuentes)
            .Empty()
            .When(x => x.EsServicio)
            .WithMessage("Un servicio no puede tener fuentes de proveedor. Quite las fuentes antes de convertirlo en servicio.");
    }
}
