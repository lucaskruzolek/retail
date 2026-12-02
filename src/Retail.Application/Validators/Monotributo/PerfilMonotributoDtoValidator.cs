using FluentValidation;
using Retail.Application.DTOs.Monotributo;
using Retail.Domain.Entities;

namespace Retail.Application.Validators.Monotributo;

/// <summary>
/// Validador de frontera del perfil del monotributo (MM-06). Repite las reglas de <c>ConfiguracionComercial</c> para que
/// la pantalla muestre errores de validación y no excepciones de dominio, y agrega los límites de las columnas de la base.
/// </summary>
public class PerfilMonotributoDtoValidator : AbstractValidator<PerfilMonotributoDto>
{
    /// <summary>Máximo exclusivo de superficie y energía: las columnas son decimal(10,2).</summary>
    public const decimal LimiteSuperficieYEnergia = 100_000_000m;

    /// <summary>Máximo exclusivo de los alquileres: la columna es decimal(18,2).</summary>
    public const decimal LimiteAlquileres = 1_000_000_000_000_000m;

    public PerfilMonotributoDtoValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.Categoria)
            .Must(letra => EscalaMonotributo.EsLetraValida(char.ToUpperInvariant(letra)))
            .WithMessage($"Elija la categoría del monotributo, de {EscalaMonotributo.LetraPrimera} a {EscalaMonotributo.LetraUltima}.");

        RuleFor(x => x.SuperficieM2)
            .GreaterThanOrEqualTo(0m).WithMessage("La superficie no puede ser negativa.")
            .LessThan(LimiteSuperficieYEnergia).WithMessage("La superficie es demasiado grande.");

        RuleFor(x => x.EnergiaKwh)
            .GreaterThanOrEqualTo(0m).WithMessage("La energía no puede ser negativa.")
            .LessThan(LimiteSuperficieYEnergia).WithMessage("La energía es demasiado grande.");

        RuleFor(x => x.Alquileres)
            .GreaterThanOrEqualTo(0m).WithMessage("Los alquileres no pueden ser negativos.")
            .LessThan(LimiteAlquileres).WithMessage("Los alquileres son demasiado grandes.");
    }
}
