using FluentValidation;
using Retail.Application.DTOs.Gastos;
using Retail.Domain.Entities;

namespace Retail.Application.Validators.Gastos;

/// <summary>Validación del filtro de la lista de gastos.</summary>
public class FiltroGastosValidator : AbstractValidator<FiltroGastosDto>
{
    public FiltroGastosValidator()
    {
        RuleFor(x => x.Hasta)
            .GreaterThanOrEqualTo(x => x.Desde)
            .WithMessage("La fecha desde no puede ser posterior a la fecha hasta.");

        RuleFor(x => x.Categoria)
            .IsInEnum().WithMessage("La categoría del gasto no es válida.")
            .When(x => x.Categoria.HasValue);

        RuleFor(x => x.TipoComprobante)
            .Must(tipo => tipo is Compra.TipoFactura or Compra.TipoRemito)
            .WithMessage("El tipo de comprobante debe ser Factura o Remito.")
            .When(x => x.TipoComprobante is not null);
    }
}
