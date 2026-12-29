using FluentValidation;
using Retail.Application.DTOs.Liquidaciones;
using Retail.Domain.Enums;

namespace Retail.Application.Validators.Liquidaciones;

/// <summary>Valida la confirmación de una liquidación de cuenta corriente (RF-39).</summary>
public class LiquidarCuentaValidator : AbstractValidator<LiquidarCuentaDto>
{
    public LiquidarCuentaValidator()
    {
        RuleFor(x => x.IdCliente).GreaterThan(0).WithMessage("El identificador de cliente debe ser válido.");
        RuleFor(x => x.IdTurno).GreaterThan(0).WithMessage("El identificador de turno de caja debe ser válido.");
        RuleFor(x => x.IdUsuario).GreaterThan(0).WithMessage("El identificador de operador debe ser válido.");

        RuleFor(x => x.IdsVentas)
            .NotEmpty().WithMessage("Elija al menos una venta para liquidar.")
            .Must(ids => ids is null || ids.Distinct().Count() == ids.Count).WithMessage("Hay ventas repetidas en la liquidación.");

        RuleFor(x => x.ModoPrecio)
            .IsInEnum().WithMessage("Elija si se mantienen los precios originales o se actualizan a los de hoy.");

        RuleFor(x => x.MedioPago)
            .IsInEnum().WithMessage("Debe especificar un medio de pago válido.")
            .NotEqual(MedioPagoEnum.CuentaCorriente).WithMessage("Una cuenta corriente no se cancela con cuenta corriente.");

        RuleFor(x => x.Referencia).MaximumLength(100).WithMessage("La referencia del cobro no puede exceder 100 caracteres.");
    }
}
