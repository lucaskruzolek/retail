using FluentValidation;
using Retail.Application.DTOs.Proveedores;
using Retail.Domain.Common;
using Retail.Domain.Entities;

namespace Retail.Application.Validators.Proveedores;

/// <summary>
/// Validador declarativo para el alta manual de un ítem del catálogo de un proveedor (RF-05). Los límites son los de
/// la entidad y de las reglas de clasificación.
/// </summary>
public class CrearItemCatalogoValidator : AbstractValidator<CrearItemCatalogoDto>
{
    public CrearItemCatalogoValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.IdProveedor)
            .GreaterThan(0).WithMessage("Debe indicar el proveedor del ítem.");

        RuleFor(x => x.CodigoProveedor)
            .NotEmpty().WithMessage("El código del proveedor es obligatorio.")
            .MaximumLength(CatalogoProveedor.LongitudMaximaCodigo)
            .WithMessage($"El código del proveedor no puede superar los {CatalogoProveedor.LongitudMaximaCodigo} caracteres.");

        RuleFor(x => x.Descripcion)
            .NotEmpty().WithMessage("La descripción es obligatoria.")
            .MaximumLength(CatalogoProveedor.LongitudMaximaDescripcion)
            .WithMessage($"La descripción no puede superar los {CatalogoProveedor.LongitudMaximaDescripcion} caracteres.");

        RuleFor(x => x.CostoReposicion)
            .GreaterThan(0m).WithMessage("El costo de reposición debe ser mayor a cero.");

        RuleFor(x => x.CodigoBarras)
            .MaximumLength(CatalogoProveedor.LongitudMaximaCodigoBarras)
            .WithMessage($"El código de barras no puede superar los {CatalogoProveedor.LongitudMaximaCodigoBarras} caracteres.");

        RuleFor(x => x.RubroProveedor)
            .MaximumLength(ReglasClasificacion.LongitudMaximaTextoDeProveedor)
            .WithMessage($"El rubro no puede superar los {ReglasClasificacion.LongitudMaximaTextoDeProveedor} caracteres.");

        RuleFor(x => x.CategoriaProveedor)
            .MaximumLength(ReglasClasificacion.LongitudMaximaTextoDeProveedor)
            .WithMessage($"La categoría no puede superar los {ReglasClasificacion.LongitudMaximaTextoDeProveedor} caracteres.");

        RuleFor(x => x.MarcaProveedor)
            .MaximumLength(ReglasClasificacion.LongitudMaximaTextoDeProveedor)
            .WithMessage($"La marca no puede superar los {ReglasClasificacion.LongitudMaximaTextoDeProveedor} caracteres.");
    }
}
