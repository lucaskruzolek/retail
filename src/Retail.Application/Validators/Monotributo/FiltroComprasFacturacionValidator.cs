using FluentValidation;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.DTOs.Reportes;
using Retail.Application.Validators.Reportes;

namespace Retail.Application.Validators.Monotributo;

/// <summary>
/// Valida los parámetros de "Compras y facturación" (MM-27). Además de las reglas comunes de todo período, acota el
/// largo para que la consulta por día devuelva a lo sumo unas 1.830 filas ya agregadas (D-32: acotar en lugar de
/// paginar).
/// </summary>
public class FiltroComprasFacturacionValidator : FiltroPeriodoValidatorBase<FiltroComprasFacturacionDto>
{
    /// <summary>Largo máximo del período, en años, para cualquier agrupación.</summary>
    public const int MaximoAnios = FiltroVentasPorPeriodoValidator.MaximoAniosConAgrupacionSemanal;

    public const int MinimoMesesVentana = 2;

    public const int MaximoMesesVentana = 12;

    public const decimal MinimoUmbral = 1m;

    public const decimal MaximoUmbral = 500m;

    public FiltroComprasFacturacionValidator(TimeProvider reloj)
        : base(reloj)
    {
        RuleFor(x => x.Agrupacion).IsInEnum().WithMessage("La agrupación no es válida.");
        RuleFor(x => x.Modo).IsInEnum().WithMessage("El modo de acumulación no es válido.");

        RuleFor(x => x.Hasta)
            .Must((filtro, hasta) => EntraEnAnios(filtro.Desde, hasta, MaximoAnios))
            .WithMessage($"El período no puede superar los {MaximoAnios} años.");

        RuleFor(x => x.Hasta)
            .Must((filtro, hasta) =>
                hasta.DayNumber - filtro.Desde.DayNumber + 1 <= FiltroVentasPorPeriodoValidator.MaximoDiasConAgrupacionDiaria)
            .When(x => x.Agrupacion == AgrupacionTemporalEnum.Dia)
            .WithMessage($"Agrupado por día, el período no puede superar los {FiltroVentasPorPeriodoValidator.MaximoDiasConAgrupacionDiaria} días.");

        // La ventana móvil suma meses completos: con días o semanas no tiene un sentido claro.
        RuleFor(x => x.Agrupacion)
            .Equal(AgrupacionTemporalEnum.Mes)
            .When(x => x.Modo == ModoAcumulacionEnum.VentanaMovil)
            .WithMessage("La ventana móvil solo se puede usar agrupando por mes.");

        RuleFor(x => x.MesesVentana)
            .InclusiveBetween(MinimoMesesVentana, MaximoMesesVentana)
            .When(x => x.Modo == ModoAcumulacionEnum.VentanaMovil)
            .WithMessage($"La ventana móvil debe tener entre {MinimoMesesVentana} y {MaximoMesesVentana} meses.");

        RuleFor(x => x.UmbralPorcentaje)
            .InclusiveBetween(MinimoUmbral, MaximoUmbral)
            .WithMessage("El umbral debe estar entre 1 % y 500 %.");
    }
}
