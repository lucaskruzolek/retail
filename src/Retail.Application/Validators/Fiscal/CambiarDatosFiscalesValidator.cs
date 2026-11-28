using FluentValidation;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.Validators.Common;

namespace Retail.Application.Validators.Fiscal;

/// <summary>
/// Validador de frontera del cambio de datos fiscales del comercio (FE-02, FE-03, FE-20). Repite en la frontera las
/// reglas de <c>ConfiguracionComercial</c> para que la pantalla muestre errores de validación y no excepciones de
/// dominio. El bloqueo de FE-04 no está acá: debe mirar otros agregados y lo aplica el servicio.
/// </summary>
public class CambiarDatosFiscalesValidator : AbstractValidator<CambiarDatosFiscalesDto>
{
    public CambiarDatosFiscalesValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.CondicionFiscalEmisor)
            .IsInEnum().WithMessage("Elija la condición fiscal del comercio.");

        RuleFor(x => x.CuitEmisor)
            .Cuit();

        RuleFor(x => x.TopeConsumidorFinalAnonimo)
            .GreaterThan(0m).WithMessage("El tope para consumidor final anónimo debe ser mayor que cero.");
    }
}
