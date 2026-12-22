using FluentValidation;
using Retail.Application.DTOs.Proveedores;
using Retail.Domain.Common;
using Retail.Domain.Entities;

namespace Retail.Application.Validators.Proveedores;

/// <summary>
/// Validador declarativo para la edición manual de un ítem del catálogo de un proveedor (RF-05).
/// </summary>
public class ActualizarItemCatalogoValidator : AbstractValidator<ActualizarItemCatalogoDto>
{
    public ActualizarItemCatalogoValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.IdCatalogoProveedor)
            .GreaterThan(0).WithMessage("Debe indicar el ítem a editar.");

        RuleFor(x => x.Descripcion)
            .NotEmpty().WithMessage("La descripción es obligatoria.")
            .MaximumLength(CatalogoProveedor.LongitudMaximaDescripcion)
            .WithMessage($"La descripción no puede superar los {CatalogoProveedor.LongitudMaximaDescripcion} caracteres.");

        RuleFor(x => x.CostoReposicion)
            .GreaterThan(0m).WithMessage("El costo de reposición debe ser mayor a cero.");

        RuleFor(x => x.CodigoBarras)
            .MaximumLength(CatalogoProveedor.LongitudMaximaCodigoBarras)
            .WithMessage($"El código de barras no puede superar los {CatalogoProveedor.LongitudMaximaCodigoBarras} caracteres.");

        RuleFor(x => x.MarcaProveedor)
            .MaximumLength(ReglasClasificacion.LongitudMaximaTextoDeProveedor)
            .WithMessage($"La marca no puede superar los {ReglasClasificacion.LongitudMaximaTextoDeProveedor} caracteres.");
    }
}
