using FluentValidation;
using Retail.Application.DTOs.Monotributo;
using Retail.Domain.Entities;

namespace Retail.Application.Validators.Monotributo;

/// <summary>
/// Validador de frontera de la actualización de una escala del monotributo (MM-02). Chequea la forma de los datos (once
/// categorías de A a K, valores positivos, fuente y porcentaje); la invariante "los topes no decrecen de A a K" la
/// custodia <c>EscalaMonotributo</c>, que vuelve a validar todo.
/// </summary>
public class ActualizarEscalaMonotributoDtoValidator : AbstractValidator<ActualizarEscalaMonotributoDto>
{
    /// <summary>Máximo exclusivo de los importes: las columnas son decimal(18,2).</summary>
    public const decimal LimiteImporte = 1_000_000_000_000_000m;

    /// <summary>Máximo exclusivo de superficie y energía: las columnas son decimal(10,2).</summary>
    public const decimal LimiteSuperficieYEnergia = 100_000_000m;

    public ActualizarEscalaMonotributoDtoValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.Fuente)
            .Must(valor => !string.IsNullOrWhiteSpace(valor)).WithMessage("La fuente de la escala es obligatoria.")
            .Must(valor => valor.Trim().Length <= EscalaMonotributo.LongitudMaximaFuente)
            .WithMessage($"La fuente no puede superar los {EscalaMonotributo.LongitudMaximaFuente} caracteres.");

        RuleFor(x => x.PrecioUnitarioMaximo)
            .GreaterThan(0m).WithMessage("El precio unitario máximo debe ser mayor que cero.")
            .LessThan(LimiteImporte).WithMessage("El precio unitario máximo es demasiado grande.");

        RuleFor(x => x.PorcentajeComprasExclusion!.Value)
            .InclusiveBetween(1m, 100m).WithMessage("El porcentaje de compras debe estar entre 1 y 100.")
            .When(x => x.PorcentajeComprasExclusion is not null);

        RuleFor(x => x.Categorias)
            .NotNull().WithMessage("Faltan las categorías de la escala.")
            .Must(categorias => categorias.Count == EscalaMonotributo.CantidadCategorias)
            .WithMessage($"La escala debe tener exactamente {EscalaMonotributo.CantidadCategorias} categorías.")
            .Must(categorias => categorias.Select(c => c.Letra).Distinct().Count() == categorias.Count
                && categorias.All(c => EscalaMonotributo.EsLetraValida(c.Letra)))
            .WithMessage($"Las categorías deben ser las letras de {EscalaMonotributo.LetraPrimera} a {EscalaMonotributo.LetraUltima}, sin repetir ninguna.");

        RuleForEach(x => x.Categorias).ChildRules(categoria =>
        {
            categoria.RuleFor(c => c.TopeIngresos)
                .GreaterThan(0m).WithMessage("El tope de ingresos debe ser mayor que cero.")
                .LessThan(LimiteImporte).WithMessage("El tope de ingresos es demasiado grande.");

            categoria.RuleFor(c => c.SuperficieM2)
                .GreaterThan(0m).WithMessage("La superficie máxima debe ser mayor que cero.")
                .LessThan(LimiteSuperficieYEnergia).WithMessage("La superficie máxima es demasiado grande.");

            categoria.RuleFor(c => c.EnergiaKwh)
                .GreaterThan(0m).WithMessage("La energía máxima debe ser mayor que cero.")
                .LessThan(LimiteSuperficieYEnergia).WithMessage("La energía máxima es demasiado grande.");

            categoria.RuleFor(c => c.Alquileres)
                .GreaterThan(0m).WithMessage("Los alquileres máximos deben ser mayores que cero.")
                .LessThan(LimiteImporte).WithMessage("Los alquileres máximos son demasiado grandes.");
        });
    }
}
