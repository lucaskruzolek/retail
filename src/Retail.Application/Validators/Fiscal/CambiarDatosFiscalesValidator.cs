using FluentValidation;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.Validators.Common;
using Retail.Domain.Entities;

namespace Retail.Application.Validators.Fiscal;

/// <summary>
/// Validador de frontera del cambio de datos fiscales del comercio (FE-02, FE-03, FE-20) y, desde el Módulo 5.5, de la
/// política de facturación y los datos del emisor (VF-02, VF-14). Repite en la frontera las reglas de
/// <c>ConfiguracionComercial</c> para que la pantalla muestre errores de validación y no excepciones de dominio. El
/// bloqueo de FE-04 no está acá: debe mirar otros agregados y lo aplica el servicio.
/// </summary>
public class CambiarDatosFiscalesValidator : AbstractValidator<CambiarDatosFiscalesDto>
{
    public CambiarDatosFiscalesValidator(TimeProvider reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.CondicionFiscalEmisor)
            .IsInEnum().WithMessage("Elija la condición fiscal del comercio.");

        RuleFor(x => x.CuitEmisor)
            .Cuit();

        RuleFor(x => x.TopeConsumidorFinalAnonimo)
            .GreaterThan(0m).WithMessage("El tope para consumidor final anónimo debe ser mayor que cero.");

        RuleFor(x => x.PoliticaFacturacion!.Value)
            .IsInEnum().WithMessage("Elija la política de facturación.")
            .When(x => x.PoliticaFacturacion is not null);

        // Los datos del emisor van juntos: si se informa alguno, los cuatro son obligatorios.
        When(x => x.InformaDatosEmisor, () =>
        {
            RuleFor(x => x.RazonSocialEmisor)
                .Must(valor => !string.IsNullOrWhiteSpace(valor)).WithMessage("La razón social es obligatoria.")
                .Must(valor => valor!.Trim().Length <= ConfiguracionComercial.LongitudMaximaRazonSocialEmisor)
                .WithMessage($"La razón social no puede superar los {ConfiguracionComercial.LongitudMaximaRazonSocialEmisor} caracteres.");

            RuleFor(x => x.DomicilioComercialEmisor)
                .Must(valor => !string.IsNullOrWhiteSpace(valor)).WithMessage("El domicilio comercial es obligatorio.")
                .Must(valor => valor!.Trim().Length <= ConfiguracionComercial.LongitudMaximaDomicilioComercialEmisor)
                .WithMessage($"El domicilio comercial no puede superar los {ConfiguracionComercial.LongitudMaximaDomicilioComercialEmisor} caracteres.");

            RuleFor(x => x.IngresosBrutosEmisor)
                .Must(valor => !string.IsNullOrWhiteSpace(valor)).WithMessage("El número de Ingresos Brutos es obligatorio.")
                .Must(valor => valor!.Trim().Length <= ConfiguracionComercial.LongitudMaximaIngresosBrutosEmisor)
                .WithMessage($"El número de Ingresos Brutos no puede superar los {ConfiguracionComercial.LongitudMaximaIngresosBrutosEmisor} caracteres.");

            RuleFor(x => x.InicioActividadesEmisor)
                .NotNull().WithMessage("La fecha de inicio de actividades es obligatoria.")
                .Must(fecha => fecha!.Value <= DateOnly.FromDateTime(reloj.GetLocalNow().DateTime))
                .WithMessage("La fecha de inicio de actividades no puede ser futura.");
        });
    }
}
