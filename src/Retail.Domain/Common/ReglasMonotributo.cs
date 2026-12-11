using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;

namespace Retail.Domain.Common;

/// <summary>
/// Reglas puras del monotributo (Módulo 5.7). No leen el reloj ni la base: reciben la escala y la fecha, de modo que se
/// prueban sin infraestructura. Los valores del régimen (topes, precio máximo) viven en <see cref="EscalaMonotributo"/>,
/// no acá (MM-03).
/// </summary>
public static class ReglasMonotributo
{
    /// <summary>Fracción del tope de la categoría declarada desde la que el nivel es <c>Atencion</c> (MM-15).</summary>
    public const decimal UmbralAtencion = 0.80m;

    /// <summary>Fracción del tope de la categoría declarada que, superada, lleva a <c>SuperaCategoria</c> (MM-15).</summary>
    public const decimal UmbralSuperaCategoria = 1.00m;

    /// <summary>Fracción del tope de la categoría máxima que, superada, es <c>RiesgoExclusion</c> (MM-15).</summary>
    public const decimal UmbralRiesgoExclusion = 0.90m;

    /// <summary>Día del mes de agosto y de febrero en que vence el trámite de recategorización.</summary>
    public const int DiaVencimientoTramite = 5;

    /// <summary>
    /// Determina la categoría mínima cuyo tope admite los ingresos: un valor igual al tope entra. Si superan el tope de
    /// la K, el comercio queda excluido del régimen (MM-07 modificada por MM-26, §13.R). Solo se evalúan los ingresos:
    /// la superficie, la energía y los alquileres no se monitorean (MM-26).
    /// </summary>
    /// <exception cref="DomainException">Los ingresos son negativos.</exception>
    public static ResultadoCategoria DeterminarCategoria(EscalaMonotributo escala, decimal ingresos)
    {
        ArgumentNullException.ThrowIfNull(escala);

        if (ingresos < 0m)
        {
            throw new DomainException("Los ingresos del monotributo no pueden ser negativos.");
        }

        // Las categorías vienen ordenadas de A a K: la primera que admite los ingresos es la mínima.
        var categoria = escala.Categorias.FirstOrDefault(c => ingresos <= c.TopeIngresosAnuales);
        return new ResultadoCategoria(categoria?.Letra);
    }

    /// <summary>
    /// Cierre del semestre calendario en curso (30/06 o 31/12): define qué 12 meses se evalúan en la próxima
    /// recategorización. Si <paramref name="hoy"/> es el día del cierre, devuelve ese mismo día (MM-08, §13.R).
    /// </summary>
    public static DateOnly ProximaRecategorizacion(DateOnly hoy)
    {
        var cierreDeJunio = new DateOnly(hoy.Year, 6, 30);
        return hoy <= cierreDeJunio ? cierreDeJunio : new DateOnly(hoy.Year, 12, 31);
    }

    /// <summary>
    /// Los 12 meses que terminan en el cierre del semestre: con cierre 30/06/2027 son 01/07/2026 a 30/06/2027.
    /// </summary>
    /// <exception cref="DomainException">La fecha no es un cierre de semestre (30/06 o 31/12).</exception>
    public static (DateOnly Desde, DateOnly Hasta) PeriodoEvaluado(DateOnly cierreSemestre)
    {
        ExigirCierreDeSemestre(cierreSemestre);
        return (cierreSemestre.AddYears(-1).AddDays(1), cierreSemestre);
    }

    /// <summary>
    /// Último día para hacer el trámite de recategorización de ese cierre: el 5 de agosto (cierre 30/06) o el 5 de
    /// febrero del año siguiente (cierre 31/12).
    /// </summary>
    /// <exception cref="DomainException">La fecha no es un cierre de semestre (30/06 o 31/12).</exception>
    public static DateOnly VencimientoTramite(DateOnly cierreSemestre)
    {
        ExigirCierreDeSemestre(cierreSemestre);
        return cierreSemestre.Month == 6
            ? new DateOnly(cierreSemestre.Year, 8, DiaVencimientoTramite)
            : new DateOnly(cierreSemestre.Year + 1, 2, DiaVencimientoTramite);
    }

    /// <summary>
    /// Nivel de alerta de los ingresos de los últimos 12 meses (MM-15). Precedencia, de la más grave a la menos grave:
    /// <c>Excluido</c> (supera el tope de la categoría máxima); <c>RiesgoExclusion</c> (supera el 90 % de ese tope);
    /// <c>SuperaCategoria</c> (supera el tope de la declarada); <c>Atencion</c> (80 % o más del tope de la declarada);
    /// si no, <c>Ok</c>. Todas las comparaciones son estrictas salvo la de Atención: igual al tope todavía entra.
    /// </summary>
    public static NivelAlertaMonotributoEnum NivelAlerta(
        decimal ingresos12Meses,
        decimal topeCategoriaDeclarada,
        decimal topeCategoriaMaxima)
    {
        if (ingresos12Meses > topeCategoriaMaxima)
        {
            return NivelAlertaMonotributoEnum.Excluido;
        }

        if (ingresos12Meses > topeCategoriaMaxima * UmbralRiesgoExclusion)
        {
            return NivelAlertaMonotributoEnum.RiesgoExclusion;
        }

        if (ingresos12Meses > topeCategoriaDeclarada * UmbralSuperaCategoria)
        {
            return NivelAlertaMonotributoEnum.SuperaCategoria;
        }

        return ingresos12Meses >= topeCategoriaDeclarada * UmbralAtencion
            ? NivelAlertaMonotributoEnum.Atencion
            : NivelAlertaMonotributoEnum.Ok;
    }

    /// <summary>
    /// Compras sobre facturado, en porcentaje (MM-27): 60 significa que se compró el 60 % de lo que se facturó. Es
    /// <c>null</c> si no hay facturación, porque la división no tiene sentido.
    /// </summary>
    public static decimal? RelacionCompras(decimal facturado, decimal compras)
    {
        return facturado > 0m ? compras / facturado * 100m : null;
    }

    /// <summary>
    /// Compara las compras facturadas con lo facturado de un período (MM-27). Las compras superan el umbral si son
    /// estrictamente mayores que <paramref name="umbralPorcentaje"/> % de lo facturado: igual al umbral todavía está en
    /// orden. Con compras y sin facturación el resultado es <c>SinFacturacion</c>.
    /// </summary>
    /// <param name="facturado">Lo facturado en el período.</param>
    /// <param name="compras">Las compras facturadas del período.</param>
    /// <param name="umbralPorcentaje">Porcentaje de lo facturado que las compras no deberían superar (100 = igualarlo).</param>
    /// <exception cref="DomainException">Las compras son negativas o el umbral no es positivo.</exception>
    public static EstadoRelacionComprasEnum EvaluarRelacionCompras(decimal facturado, decimal compras, decimal umbralPorcentaje)
    {
        if (compras < 0m)
        {
            throw new DomainException("Las compras no pueden ser negativas.");
        }

        if (umbralPorcentaje <= 0m)
        {
            throw new DomainException("El umbral de la relación entre compras y facturado debe ser mayor que cero.");
        }

        // Con notas de crédito (MM-21) lo facturado neto de un período podría quedar en cero o negativo: no hay base.
        if (facturado <= 0m)
        {
            return compras == 0m ? EstadoRelacionComprasEnum.SinMovimiento : EstadoRelacionComprasEnum.SinFacturacion;
        }

        return compras > facturado * umbralPorcentaje / 100m
            ? EstadoRelacionComprasEnum.SuperaUmbral
            : EstadoRelacionComprasEnum.Ok;
    }

    private static void ExigirCierreDeSemestre(DateOnly fecha)
    {
        var esCierre = (fecha.Month == 6 && fecha.Day == 30) || (fecha.Month == 12 && fecha.Day == 31);
        if (!esCierre)
        {
            throw new DomainException("La fecha debe ser un cierre de semestre: 30 de junio o 31 de diciembre.");
        }
    }
}
