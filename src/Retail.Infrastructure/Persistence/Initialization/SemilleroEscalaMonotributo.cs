using Microsoft.EntityFrameworkCore;
using Retail.Domain.Entities;
using Retail.Domain.ValueObjects;
using Retail.Infrastructure.Persistence.Context;

namespace Retail.Infrastructure.Persistence.Initialization;

/// <summary>
/// Siembra la escala del monotributo vigente al implementar el Módulo 5.7 (MM-05): un gerente sin contador no puede
/// cargar 44 valores en blanco, así que el sistema arranca con una escala correcta que luego él actualiza (MM-17).
/// </summary>
/// <remarks>
/// Es un dato de referencia necesario en producción (no un dato de demostración). Es idempotente: si ya existe una
/// escala con esa fecha de vigencia, incluso dada de baja, no hace nada, para no pisar lo que el comercio editó ni
/// resucitar lo que dio de baja. Los valores salen de la verificación normativa de la sección 13.1 del plan.
/// </remarks>
public static class SemilleroEscalaMonotributo
{
    /// <summary>Fecha desde la que rige la escala sembrada (valores de ARCA desde el 1 de agosto de 2026).</summary>
    public static readonly DateOnly VigenteDesde = new(2026, 8, 1);

    /// <summary>Origen de los valores sembrados.</summary>
    public const string Fuente = "https://arca.gob.ar/monotributo/categorias.asp (consultada el 2026-12-01)";

    /// <summary>Precio unitario máximo de venta de cosas muebles vigente desde esa fecha.</summary>
    public const decimal PrecioUnitarioMaximo = 716_840.77m;

    /// <summary>Porcentaje de compras de la causal de exclusión para venta de bienes (§13.R, MM-14).</summary>
    public const decimal PorcentajeComprasExclusion = 80m;

    /// <summary>Las once categorías de la escala vigente desde el 2026-08-01 (sección 13.1 del plan).</summary>
    public static IReadOnlyList<ValoresCategoriaMonotributo> Categorias { get; } =
    [
        new('A', 12_009_410.45m, 30m, 3_330m, 2_792_886.15m),
        new('B', 17_595_182.74m, 45m, 5_000m, 2_792_886.15m),
        new('C', 24_670_494.31m, 60m, 6_700m, 3_816_944.41m),
        new('D', 30_628_651.43m, 85m, 10_000m, 3_816_944.41m),
        new('E', 36_028_231.33m, 110m, 13_000m, 4_841_002.66m),
        new('F', 45_151_659.41m, 150m, 16_500m, 4_841_002.66m),
        new('G', 53_995_798.87m, 200m, 20_000m, 5_771_964.69m),
        new('H', 81_924_660.37m, 200m, 20_000m, 8_378_658.45m),
        new('I', 91_699_761.90m, 200m, 20_000m, 8_378_658.45m),
        new('J', 105_012_519.20m, 200m, 20_000m, 8_378_658.45m),
        new('K', 126_610_838.75m, 200m, 20_000m, 8_378_658.45m)
    ];

    /// <summary>
    /// Crea la escala inicial si todavía no existe.
    /// </summary>
    /// <returns><c>true</c> si la creó; <c>false</c> si ya existía una escala con esa fecha de vigencia.</returns>
    public static async Task<bool> SembrarAsync(RetailDbContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var existe = await context.EscalasMonotributo
            .IgnoreQueryFilters()
            .AnyAsync(e => e.VigenteDesde == VigenteDesde, cancellationToken);
        if (existe)
        {
            return false;
        }

        var escala = EscalaMonotributo.Crear(VigenteDesde, Fuente, PrecioUnitarioMaximo, PorcentajeComprasExclusion, Categorias);
        context.EscalasMonotributo.Add(escala);
        await context.SaveChangesAsync(cancellationToken);
        return true;
    }
}
