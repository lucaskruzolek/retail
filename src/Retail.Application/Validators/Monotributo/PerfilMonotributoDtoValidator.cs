using FluentValidation;
using Retail.Application.DTOs.Monotributo;
using Retail.Domain.Entities;

namespace Retail.Application.Validators.Monotributo;

/// <summary>
/// Validador de frontera del perfil del monotributo (MM-06). Repite la regla de <c>ConfiguracionComercial</c> para que la
/// pantalla muestre un error de validación y no una excepción de dominio.
/// </summary>
public class PerfilMonotributoDtoValidator : AbstractValidator<PerfilMonotributoDto>
{
    public PerfilMonotributoDtoValidator()
    {
        RuleFor(x => x.Categoria)
            .Must(letra => EscalaMonotributo.EsLetraValida(char.ToUpperInvariant(letra)))
            .WithMessage($"Elija la categoría del monotributo, de {EscalaMonotributo.LetraPrimera} a {EscalaMonotributo.LetraUltima}.");
    }
}
