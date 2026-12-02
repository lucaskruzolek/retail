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
    /// Determina la categoría mínima que admite <b>todos</b> los parámetros: un valor igual al tope entra. Si cualquiera
    /// supera el máximo de la K, el comercio queda excluido del régimen (MM-07, §13.R).
    /// </summary>
    /// <exception cref="DomainException">Algún parámetro es negativo.</exception>
    public static ResultadoCategoria DeterminarCategoria(
        EscalaMonotributo escala,
        decimal ingresos,
        decimal superficie,
        decimal energia,
        decimal alquileres)
    {
        ArgumentNullException.ThrowIfNull(escala);

        if (ingresos < 0m || superficie < 0m || energia < 0m || alquileres < 0m)
        {
            throw new DomainException("Los parámetros del monotributo no pueden ser negativos.");
        }

        var categorias = escala.Categorias;
        var exigidas = new[]
        {
            IndiceMinimo(categorias, ingresos, c => c.TopeIngresosAnuales),
            IndiceMinimo(categorias, superficie, c => c.SuperficieMaximaM2),
            IndiceMinimo(categorias, energia, c => c.EnergiaMaximaKwh),
            IndiceMinimo(categorias, alquileres, c => c.AlquileresMaximosAnuales)
        };

        var mayor = exigidas.Max();
        var limitante = (ParametroMonotributoEnum)Array.IndexOf(exigidas, mayor);

        // Un índice igual a la cantidad de categorías significa "ninguna lo admite".
        return mayor >= categorias.Count
            ? new ResultadoCategoria(null, true, limitante)
            : new ResultadoCategoria(categorias[mayor].Letra, false, limitante);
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

    private static int IndiceMinimo(
        IReadOnlyList<CategoriaMonotributo> categorias,
        decimal valor,
        Func<CategoriaMonotributo, decimal> maximo)
    {
        for (var i = 0; i < categorias.Count; i++)
        {
            if (valor <= maximo(categorias[i]))
            {
                return i;
            }
        }

        return categorias.Count;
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
