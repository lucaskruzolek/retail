using Retail.Application.DTOs.Monotributo;
using Retail.Application.DTOs.Monotributo.Consultas;
using Retail.Application.DTOs.Reportes;
using Retail.Domain.Common;

namespace Retail.Application.Services.Monotributo;

/// <summary>
/// Arma la serie de "Compras y facturación" (MM-27) a partir de los importes por día que devuelve SQL. Es una función
/// pura: no lee el reloj ni la base, de modo que cada modo de acumulación se prueba con números escritos a mano.
/// </summary>
/// <remarks>
/// Agrupar y acumular en memoria no contradice la Ley 8: SQL ya sumó por día y entran a lo sumo unas 1.830 filas por
/// serie (5 años, ver <c>FiltroComprasFacturacionValidator</c>). Es el mismo criterio que el desglose por medio de pago
/// de D-34: se combinan filas agregadas, no tablas.
/// </remarks>
internal static class SerieComprasFacturacion
{
    /// <summary>
    /// Primer día que hay que consultar. Con la ventana móvil, el primer mes visible necesita los N − 1 meses anteriores
    /// completos para sumar su ventana; en los otros modos alcanza con <c>Desde</c>.
    /// </summary>
    public static DateOnly InicioDeConsulta(FiltroComprasFacturacionDto filtro)
    {
        ArgumentNullException.ThrowIfNull(filtro);

        if (filtro.Modo != ModoAcumulacionEnum.VentanaMovil)
        {
            return filtro.Desde;
        }

        var primerMes = new DateOnly(filtro.Desde.Year, filtro.Desde.Month, 1);
        return primerMes.AddMonths(-(filtro.MesesVentana - 1));
    }

    /// <summary>El día, el lunes de su semana (D-10) o el día 1 de su mes.</summary>
    public static DateOnly InicioDelPeriodo(DateOnly dia, AgrupacionTemporalEnum agrupacion)
    {
        return agrupacion switch
        {
            // DayOfWeek empieza en domingo (0): el desplazamiento hasta el lunes anterior es (día + 6) mod 7.
            AgrupacionTemporalEnum.Semana => dia.AddDays(-(((int)dia.DayOfWeek + 6) % 7)),
            AgrupacionTemporalEnum.Mes => new DateOnly(dia.Year, dia.Month, 1),
            _ => dia
        };
    }

    /// <summary>Inicio del período que sigue a <paramref name="inicio"/>.</summary>
    public static DateOnly Siguiente(DateOnly inicio, AgrupacionTemporalEnum agrupacion)
    {
        return agrupacion switch
        {
            AgrupacionTemporalEnum.Semana => inicio.AddDays(7),
            AgrupacionTemporalEnum.Mes => inicio.AddMonths(1),
            _ => inicio.AddDays(1)
        };
    }

    /// <summary>
    /// Una fila por período visible, de <c>Desde</c> a <c>Hasta</c>, con 0 en los períodos sin datos. Los importes se
    /// acumulan según el modo y se redondean recién al final, sobre cada suma.
    /// </summary>
    public static IReadOnlyList<ComprasFacturacionFilaDto> Armar(
        FiltroComprasFacturacionDto filtro,
        IReadOnlyList<ImporteDiarioFila> facturado,
        IReadOnlyList<ImporteDiarioFila> compras,
        IReadOnlyList<ImporteDiarioFila> remitos)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(facturado);
        ArgumentNullException.ThrowIfNull(compras);
        ArgumentNullException.ThrowIfNull(remitos);

        var agrupacion = filtro.Agrupacion;
        var primerVisible = InicioDelPeriodo(filtro.Desde, agrupacion);
        var ultimo = InicioDelPeriodo(filtro.Hasta, agrupacion);

        // Todos los períodos consultados, también los previos que solo alimentan la ventana móvil.
        var periodos = new List<DateOnly>();
        var periodo = InicioDelPeriodo(InicioDeConsulta(filtro), agrupacion);
        while (periodo <= ultimo)
        {
            periodos.Add(periodo);
            periodo = Siguiente(periodo, agrupacion);
        }

        var facturadoPorPeriodo = ValoresPorPeriodo(facturado, periodos, agrupacion);
        var comprasPorPeriodo = ValoresPorPeriodo(compras, periodos, agrupacion);
        var remitosPorPeriodo = ValoresPorPeriodo(remitos, periodos, agrupacion);

        var filas = new List<ComprasFacturacionFilaDto>();
        var acumuladoFacturado = 0m;
        var acumuladoCompras = 0m;
        var acumuladoRemitos = 0m;

        for (var i = 0; i < periodos.Count; i++)
        {
            if (periodos[i] < primerVisible)
            {
                continue;
            }

            decimal valorFacturado;
            decimal valorCompras;
            decimal valorRemitos;
            if (filtro.Modo == ModoAcumulacionEnum.Acumulado)
            {
                acumuladoFacturado += facturadoPorPeriodo[i];
                acumuladoCompras += comprasPorPeriodo[i];
                acumuladoRemitos += remitosPorPeriodo[i];
                valorFacturado = acumuladoFacturado;
                valorCompras = acumuladoCompras;
                valorRemitos = acumuladoRemitos;
            }
            else if (filtro.Modo == ModoAcumulacionEnum.VentanaMovil)
            {
                var inicioVentana = Math.Max(0, i - (filtro.MesesVentana - 1));
                valorFacturado = SumarTramo(facturadoPorPeriodo, inicioVentana, i);
                valorCompras = SumarTramo(comprasPorPeriodo, inicioVentana, i);
                valorRemitos = SumarTramo(remitosPorPeriodo, inicioVentana, i);
            }
            else
            {
                valorFacturado = facturadoPorPeriodo[i];
                valorCompras = comprasPorPeriodo[i];
                valorRemitos = remitosPorPeriodo[i];
            }

            filas.Add(CrearFila(filtro, periodos[i], valorFacturado, valorCompras, valorRemitos));
        }

        return filas;
    }

    /// <summary>Suma de los importes cuyo día cae entre <c>Desde</c> y <c>Hasta</c>, sin la historia previa de la ventana.</summary>
    public static decimal TotalDelPeriodo(FiltroComprasFacturacionDto filtro, IReadOnlyList<ImporteDiarioFila> importes)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(importes);

        return ReglasMonetarias.Redondear(importes
            .Where(f => f.Dia >= filtro.Desde && f.Dia <= filtro.Hasta)
            .Sum(f => f.Importe));
    }

    /// <summary>La relación porcentual redondeada a dos decimales; <c>null</c> sin facturación.</summary>
    public static decimal? Relacion(decimal facturado, decimal compras)
    {
        return ReglasMonotributo.RelacionCompras(facturado, compras) is decimal relacion
            ? ReglasMonetarias.Redondear(relacion)
            : null;
    }

    private static ComprasFacturacionFilaDto CrearFila(
        FiltroComprasFacturacionDto filtro,
        DateOnly inicio,
        decimal facturado,
        decimal compras,
        decimal remitos)
    {
        var facturadoRedondeado = ReglasMonetarias.Redondear(facturado);
        var comprasRedondeadas = ReglasMonetarias.Redondear(compras);
        var fin = Siguiente(inicio, filtro.Agrupacion).AddDays(-1);

        // Con la ventana móvil la consulta empieza en un día 1, así que el primer mes visible está completo.
        var empiezaAntes = filtro.Modo != ModoAcumulacionEnum.VentanaMovil && inicio < filtro.Desde;

        return new ComprasFacturacionFilaDto(
            inicio,
            facturadoRedondeado,
            comprasRedondeadas,
            ReglasMonetarias.Redondear(remitos),
            Relacion(facturadoRedondeado, comprasRedondeadas),
            ReglasMonotributo.EvaluarRelacionCompras(facturadoRedondeado, comprasRedondeadas, filtro.UmbralPorcentaje),
            empiezaAntes || fin > filtro.Hasta);
    }

    private static decimal[] ValoresPorPeriodo(
        IReadOnlyList<ImporteDiarioFila> importes,
        List<DateOnly> periodos,
        AgrupacionTemporalEnum agrupacion)
    {
        var porInicio = importes
            .GroupBy(f => InicioDelPeriodo(f.Dia, agrupacion))
            .ToDictionary(g => g.Key, g => g.Sum(f => f.Importe));

        return periodos.Select(p => porInicio.GetValueOrDefault(p)).ToArray();
    }

    private static decimal SumarTramo(decimal[] valores, int desde, int hasta)
    {
        var suma = 0m;
        for (var i = desde; i <= hasta; i++)
        {
            suma += valores[i];
        }

        return suma;
    }
}
