using Retail.Application.DTOs.Reportes;
using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Monotributo;

/// <summary>
/// Resultado de la herramienta "Compras y facturación" (MM-27): lo que la pantalla muestra y lo que se exporta, sin volver
/// a consultar (RF-26). Los importes están redondeados a centavos.
/// </summary>
public record class ComprasFacturacionDto : ResultadoReporteDto
{
    public override string Titulo => "Compras y facturación";

    public required FiltroComprasFacturacionDto Filtro { get; init; }

    public IReadOnlyList<ComprasFacturacionFilaDto> Filas { get; init; } = [];

    /// <summary>Lo facturado entre <c>Desde</c> y <c>Hasta</c> (sin la historia previa de la ventana móvil).</summary>
    public decimal TotalFacturado { get; init; }

    public decimal TotalComprasFacturadas { get; init; }

    public decimal TotalRemitos { get; init; }

    public decimal? RelacionTotal { get; init; }

    public EstadoRelacionComprasEnum EstadoTotal { get; init; }

    /// <summary>Períodos cuyas compras superan el umbral o que tienen compras sin facturación.</summary>
    public int PeriodosConAlerta { get; init; }

    /// <summary>Categoría declarada en el perfil, o <c>null</c> si el Gerente no la cargó.</summary>
    public char? CategoriaDeclarada { get; init; }

    /// <summary>
    /// Tope anual de la categoría declarada, solo con la ventana móvil de 12 meses: es la referencia de la
    /// recategorización de oficio (las compras de 12 meses no deberían superarlo). <c>null</c> en los demás casos.
    /// </summary>
    public decimal? TopeCategoriaDeclarada { get; init; }
}
