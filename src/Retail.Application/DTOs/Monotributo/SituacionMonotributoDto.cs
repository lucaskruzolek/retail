using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Monotributo;

/// <summary>
/// Situación del comercio frente al monotributo (Módulo 5.7, RF-35): todo lo que muestra la página IU-16 y el aviso
/// del tablero. Los importes están redondeados a centavos. Los datos que dependen de la escala o del perfil vienen en
/// su valor neutro cuando <see cref="HayEscala"/> o <see cref="TienePerfil"/> son falsos.
/// </summary>
public record class SituacionMonotributoDto
{
    /// <summary>Día local (Argentina) en que se calculó la situación.</summary>
    public required DateOnly Hoy { get; init; }

    /// <summary><c>false</c> si el emisor no es monotributista (MM-01): no hay nada más que informar.</summary>
    public required bool Aplica { get; init; }

    public string? MotivoNoAplica { get; init; }

    /// <summary>El Gerente cargó el perfil del monotributo (MM-06).</summary>
    public bool TienePerfil { get; init; }

    /// <summary>Existe una escala vigente a <see cref="Hoy"/>. Sin ella no se puede calcular nada más.</summary>
    public bool HayEscala { get; init; }

    public EscalaMonotributoDto? Escala { get; init; }

    /// <summary>La escala tiene más de 6 meses desde su vigencia (MM-17).</summary>
    public bool EscalaDesactualizada { get; init; }

    public int MesesDeAntiguedadEscala { get; init; }

    public char? CategoriaDeclarada { get; init; }

    /// <summary>Categoría que corresponde a los ingresos de 12 meses y al perfil (MM-07).</summary>
    public ResultadoCategoriaDto? CategoriaCorrespondiente { get; init; }

    public NivelAlertaMonotributoEnum Nivel { get; init; }

    /// <summary>Primer día de los 12 meses calendario evaluados (el mes en curso es el último).</summary>
    public DateOnly Ventana12MesesDesde { get; init; }

    public decimal Ingresos12Meses { get; init; }

    /// <summary>Tope de ingresos de la categoría declarada; 0 si no hay perfil.</summary>
    public decimal TopeCategoriaDeclarada { get; init; }

    /// <summary>Ingresos de 12 meses sobre el tope de la declarada, en porcentaje (0 si no hay perfil).</summary>
    public decimal PorcentajeDelTope { get; init; }

    /// <summary>Los últimos 24 meses calendario, el mes en curso incluido, con 0 en los meses sin comprobantes.</summary>
    public IReadOnlyList<IngresoMensualDto> IngresosMensuales { get; init; } = [];

    // Próxima recategorización (MM-08, MM-10, MM-11)
    public DateOnly CierreSemestre { get; init; }

    public DateOnly VencimientoTramite { get; init; }

    public DateOnly PeriodoDesde { get; init; }

    public DateOnly PeriodoHasta { get; init; }

    public decimal AcumuladoPeriodo { get; init; }

    /// <summary>Estimación de lo que se habrá facturado al cierre del período (MM-11). No es un dato firme.</summary>
    public decimal ProyeccionPeriodo { get; init; }

    public ResultadoCategoriaDto? CategoriaProyectada { get; init; }

    // Coherencia (MM-12, MM-22)
    public decimal CobrosElectronicos12Meses { get; init; }

    public decimal VendidoSinFacturar12Meses { get; init; }

    /// <summary>Lo cobrado por medios electrónicos supera lo facturado.</summary>
    public bool AlertaCoherencia { get; init; }

    // Compras (MM-14, §13.R): solo las compras registradas en Retail, sin gastos
    public bool ControlComprasActivo { get; init; }

    public decimal Compras12Meses { get; init; }

    public decimal LimiteCompras { get; init; }

    public bool AlertaCompras { get; init; }

    // Precio unitario máximo (MM-13)
    public decimal PrecioUnitarioMaximo { get; init; }

    public IReadOnlyList<ArticuloSobrePrecioMaximoDto> ArticulosSobrePrecioMaximo { get; init; } = [];

    public int CantidadArticulosSobrePrecioMaximo { get; init; }

    public IReadOnlyList<ParametroEvaluadoDto> Parametros { get; init; } = [];

    /// <summary>Primer mes con un comprobante autorizado (día 1), o <c>null</c> si todavía no hay ninguno.</summary>
    public DateOnly? PrimerMesConDatosFiscales { get; init; }

    /// <summary>Hay menos de 12 meses de comprobantes: los ingresos de 12 meses subestiman la realidad (R-4).</summary>
    public bool HistoriaIncompleta { get; init; }
}
