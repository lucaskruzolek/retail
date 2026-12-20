using FluentValidation;
using Retail.Application.DTOs.Gastos;
using Retail.Domain.Entities;

namespace Retail.Application.Validators.Gastos;

/// <summary>
/// Validación de la frontera de entrada al registrar o corregir un gasto. Las invariantes las vuelve a custodiar el
/// dominio (<c>Gasto.Corregir</c>); acá se rechaza el dato mal formado con mensajes para el operador.
/// </summary>
public class DatosGastoValidator : AbstractValidator<DatosGastoDto>
{
    public DatosGastoValidator()
    {
        RuleFor(x => x.Monto)
            .GreaterThan(0m).WithMessage("El monto debe ser mayor a cero.");

        RuleFor(x => x.Categoria)
            .IsInEnum().WithMessage("La categoría del gasto no es válida.");

        RuleFor(x => x.Descripcion)
            .NotEmpty().WithMessage("La descripción es obligatoria.")
            .MaximumLength(Gasto.LongitudMaximaDescripcion)
            .WithMessage($"La descripción no puede superar los {Gasto.LongitudMaximaDescripcion} caracteres.");

        RuleFor(x => x.TipoComprobante)
            .NotEmpty().WithMessage("El tipo de comprobante es obligatorio.")
            .Must(tipo => tipo?.Trim() is Compra.TipoFactura or Compra.TipoRemito)
            .WithMessage("El tipo de comprobante debe ser Factura o Remito.");

        RuleFor(x => x.NumeroComprobante)
            .MaximumLength(50).WithMessage("El número de comprobante no puede superar los 50 caracteres.");

        RuleFor(x => x.NumeroComprobante)
            .NotEmpty().WithMessage("Una factura debe tener número de comprobante.")
            .When(x => x.TipoComprobante?.Trim() == Compra.TipoFactura);

        RuleFor(x => x.FechaEmision)
            .LessThanOrEqualTo(_ => DateTime.UtcNow.AddDays(1))
            .WithMessage("La fecha de emisión no puede ser una fecha futura.");

        RuleFor(x => x.IdProveedor)
            .GreaterThan(0).WithMessage("El proveedor seleccionado no es válido.")
            .When(x => x.IdProveedor.HasValue);
    }
}
