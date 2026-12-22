using FluentValidation;
using Retail.Application.DTOs.Common;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;

namespace Retail.Application.Validators.Common;

/// <summary>
/// Reglas de frontera de un descuento (DC-06), compartidas por ventas, presupuestos y listas.
/// </summary>
public class DescuentoDtoValidator : AbstractValidator<DescuentoDto>
{
    public DescuentoDtoValidator()
    {
        RuleFor(x => x.Tipo)
            .IsInEnum().WithMessage("El tipo de descuento no es válido.");

        RuleFor(x => x.Valor)
            .GreaterThan(0m).WithMessage("El descuento debe ser mayor que cero.")
            .Must(v => decimal.Round(v, 2) == v).WithMessage("El descuento admite hasta 2 decimales.");

        RuleFor(x => x.Valor)
            .LessThanOrEqualTo(DescuentoComercial.PorcentajeMaximo)
            .When(x => x.Tipo == TipoDescuentoEnum.Porcentaje)
            .WithMessage("El descuento porcentual no puede superar el 100 %.");
    }
}
