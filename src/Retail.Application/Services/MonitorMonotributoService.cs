using Retail.Application.DTOs.Monotributo;
using Retail.Application.DTOs.Monotributo.Consultas;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Application.Services.Monotributo;
using Retail.Application.Services.Reportes;
using Retail.Domain.Common;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;

namespace Retail.Application.Services;

/// <summary>
/// Monitor de categoría del monotributo (Módulo 5.7, RF-35). Orquesta: lee la configuración y la escala, pide al puerto
/// de lectura los totales ya agregados en SQL (MM-16: 24 filas, no miles) y delega la decisión en
/// <see cref="ReglasMonotributo"/>. No calcula categorías ni niveles por su cuenta.
/// </summary>
/// <remarks>
/// <para>
/// Convención de los «12 meses móviles» (MM-10): son los 12 meses calendario que terminan en el mes en curso, incluido,
/// desde el día 1 del mes de hace 11 meses hasta hoy. Se usan meses completos porque el comprobante se agrupa por mes
/// (MM-09); el mes en curso entra con lo facturado hasta hoy.
/// </para>
/// <para>
/// Las consultas se hacen EN SECUENCIA y nunca con <c>Task.WhenAll</c>: comparten el mismo <c>DbContext</c> y EF Core no
/// admite dos operaciones simultáneas sobre una misma instancia (Ley 8 de SISTEMA_DE_PERSISTENCIA).
/// </para>
/// </remarks>
public class MonitorMonotributoService : IMonitorMonotributoService
{
    /// <summary>Meses del gráfico de ingresos (dos años calendario móviles).</summary>
    private const int MesesDelGrafico = 24;

    /// <summary>Meses de los ingresos móviles que evalúa el régimen.</summary>
    private const int MesesMoviles = 12;

    /// <summary>Meses completos que promedia la proyección (MM-11).</summary>
    private const int MesesDelPromedio = 3;

    /// <summary>Antigüedad a partir de la cual la escala se considera desactualizada (MM-17).</summary>
    private const int MesesDeVigenciaDeLaEscala = 6;

    /// <summary>Cantidad máxima de artículos que se listan sobre el precio máximo (MM-13).</summary>
    private const int TopeArticulosListados = 50;

    private readonly IMonotributoQueryService _consultas;
    private readonly IRepository<ConfiguracionComercial> _configuraciones;
    private readonly IRepository<Usuario> _usuarios;
    private readonly TimeProvider _reloj;
    private readonly IExportadorMonotributoPdf _exportadorPdf;

    public MonitorMonotributoService(
        IMonotributoQueryService consultas,
        IRepository<ConfiguracionComercial> configuraciones,
        IRepository<Usuario> usuarios,
        TimeProvider reloj,
        IExportadorMonotributoPdf exportadorPdf)
    {
        _consultas = consultas ?? throw new ArgumentNullException(nameof(consultas));
        _configuraciones = configuraciones ?? throw new ArgumentNullException(nameof(configuraciones));
        _usuarios = usuarios ?? throw new ArgumentNullException(nameof(usuarios));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        _exportadorPdf = exportadorPdf ?? throw new ArgumentNullException(nameof(exportadorPdf));
    }


    public async Task<SituacionMonotributoDto> ObtenerSituacionAsync(int idActor, CancellationToken cancellationToken = default)
    {
        _ = await AutorizacionGerente.ExigirAsync(
            _usuarios,
            idActor,
            "Solo un Gerente puede consultar el monitor del monotributo.",
            cancellationToken);

        var hoy = _reloj.HoyLocal();
        var configuracion = await _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken);

        // MM-01: sin fila de configuración rige el valor por defecto del dominio (Responsable Inscripto).
        var condicion = configuracion?.CondicionFiscalEmisor ?? CondicionFiscalEmisorEnum.ResponsableInscripto;
        if (condicion != CondicionFiscalEmisorEnum.Monotributo)
        {
            return new SituacionMonotributoDto
            {
                Hoy = hoy,
                Aplica = false,
                MotivoNoAplica = "El monitor solo corresponde cuando el comercio factura como Monotributista."
            };
        }

        var tienePerfil = configuracion?.TienePerfilMonotributo ?? false;
        var escala = await _consultas.ObtenerEscalaVigenteAsync(hoy, cancellationToken);
        if (escala is null)
        {
            return new SituacionMonotributoDto
            {
                Hoy = hoy,
                Aplica = true,
                TienePerfil = tienePerfil,
                HayEscala = false,
                CategoriaDeclarada = configuracion?.CategoriaMonotributoDeclarada
            };
        }

        return await CalcularAsync(hoy, configuracion, escala, cancellationToken);
    }

    public async Task ExportarPdfAsync(
        int idActor,
        SituacionMonotributoDto situacion,
        Stream destino,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(situacion);
        ArgumentNullException.ThrowIfNull(destino);

        _ = await AutorizacionGerente.ExigirAsync(
            _usuarios,
            idActor,
            "Solo un Gerente puede exportar el monitor del monotributo.",
            cancellationToken);

        await _exportadorPdf.ExportarAsync(situacion, destino, cancellationToken);
    }

    private async Task<SituacionMonotributoDto> CalcularAsync(
        DateOnly hoy,
        ConfiguracionComercial? configuracion,
        EscalaMonotributo escala,
        CancellationToken cancellationToken)
    {
        var mesActual = new DateOnly(hoy.Year, hoy.Month, 1);
        var inicioDelGrafico = mesActual.AddMonths(-(MesesDelGrafico - 1));
        var inicioDeLosMoviles = mesActual.AddMonths(-(MesesMoviles - 1));

        // Perfil: sin él los parámetros físicos valen 0 y la categoría se determina solo por los ingresos.
        var superficie = configuracion?.SuperficieAfectadaM2 ?? 0m;
        var energia = configuracion?.EnergiaAnualKwh ?? 0m;
        var alquileres = configuracion?.AlquileresAnuales ?? 0m;
        var categoriaDeclarada = configuracion?.CategoriaMonotributoDeclarada;
        var tienePerfil = categoriaDeclarada is not null;

        // En secuencia: comparten el DbContext (ver el comentario de la clase).
        var filas = await _consultas.IngresosFacturadosPorMesAsync(inicioDelGrafico, hoy, cancellationToken);
        var primeraFecha = await _consultas.PrimeraFechaComprobanteAutorizadoAsync(cancellationToken);
        var rango = _reloj.CrearRangoUtc(inicioDeLosMoviles, hoy);
        var cobrosElectronicos = ReglasMonetarias.Redondear(await _consultas.CobrosElectronicosAsync(rango, cancellationToken));
        var sinFacturar = ReglasMonetarias.Redondear(await _consultas.VendidoSinFacturarAsync(rango, cancellationToken));

        var controlComprasActivo = escala.PorcentajeComprasExclusion is not null;
        var compras = controlComprasActivo
            ? ReglasMonetarias.Redondear(await _consultas.ComprasAsync(inicioDeLosMoviles, hoy, cancellationToken))
            : 0m;

        var (cantidadSobrePrecio, articulosSobrePrecio) = await _consultas.ArticulosSobrePrecioMaximoAsync(
            escala.PrecioUnitarioMaximo, TopeArticulosListados, cancellationToken);

        var ingresosMensuales = CompletarMeses(filas, inicioDelGrafico);
        var ingresos12Meses = ingresosMensuales.TakeLast(MesesMoviles).Sum(m => m.Facturado);

        var topeK = escala.CategoriaMaxima.TopeIngresosAnuales;
        var topeDeclarada = categoriaDeclarada is char letra ? escala.ObtenerCategoria(letra).TopeIngresosAnuales : 0m;

        var correspondiente = ReglasMonotributo.DeterminarCategoria(escala, ingresos12Meses, superficie, energia, alquileres);

        // Sin categoría declarada no hay tope propio contra el cual medir: se mide contra el de la K (exclusión).
        var nivel = ReglasMonotributo.NivelAlerta(ingresos12Meses, tienePerfil ? topeDeclarada : topeK, topeK);

        var (acumulado, proyeccion) = Proyectar(hoy, mesActual, ingresosMensuales, primeraFecha, out var cierre);
        var (periodoDesde, periodoHasta) = ReglasMonotributo.PeriodoEvaluado(cierre);
        var proyectada = ReglasMonotributo.DeterminarCategoria(escala, proyeccion, superficie, energia, alquileres);

        var primerMes = primeraFecha is DateOnly primera ? new DateOnly(primera.Year, primera.Month, 1) : (DateOnly?)null;
        var limiteCompras = escala.PorcentajeComprasExclusion is decimal porcentaje
            ? ReglasMonetarias.Redondear(porcentaje / 100m * topeK)
            : 0m;
        var antiguedadEnMeses = MesesCumplidos(escala.VigenteDesde, hoy);

        return new SituacionMonotributoDto
        {
            Hoy = hoy,
            Aplica = true,
            TienePerfil = tienePerfil,
            HayEscala = true,
            Escala = MapeoMonotributo.ADto(escala),
            EscalaDesactualizada = hoy > escala.VigenteDesde.AddMonths(MesesDeVigenciaDeLaEscala),
            MesesDeAntiguedadEscala = antiguedadEnMeses,
            CategoriaDeclarada = categoriaDeclarada,
            CategoriaCorrespondiente = MapeoMonotributo.ADto(correspondiente),
            Nivel = nivel,
            Ventana12MesesDesde = inicioDeLosMoviles,
            Ingresos12Meses = ingresos12Meses,
            TopeCategoriaDeclarada = topeDeclarada,
            PorcentajeDelTope = tienePerfil && topeDeclarada > 0m
                ? ReglasMonetarias.Redondear(ingresos12Meses / topeDeclarada * 100m)
                : 0m,
            IngresosMensuales = ingresosMensuales,
            CierreSemestre = cierre,
            VencimientoTramite = ReglasMonotributo.VencimientoTramite(cierre),
            PeriodoDesde = periodoDesde,
            PeriodoHasta = periodoHasta,
            AcumuladoPeriodo = acumulado,
            ProyeccionPeriodo = proyeccion,
            CategoriaProyectada = MapeoMonotributo.ADto(proyectada),
            CobrosElectronicos12Meses = cobrosElectronicos,
            VendidoSinFacturar12Meses = sinFacturar,
            AlertaCoherencia = cobrosElectronicos > ingresos12Meses,
            ControlComprasActivo = controlComprasActivo,
            Compras12Meses = compras,
            LimiteCompras = limiteCompras,
            // La causal es "alcanzar" el porcentaje del tope de la K (EscalaMonotributo.PorcentajeComprasExclusion).
            AlertaCompras = controlComprasActivo && compras >= limiteCompras,
            PrecioUnitarioMaximo = escala.PrecioUnitarioMaximo,
            ArticulosSobrePrecioMaximo = articulosSobrePrecio,
            CantidadArticulosSobrePrecioMaximo = cantidadSobrePrecio,
            Parametros = EvaluarParametros(escala, correspondiente, ingresos12Meses, superficie, energia, alquileres),
            PrimerMesConDatosFiscales = primerMes,
            // Sin un comprobante en el primer mes de la ventana de 12 meses, la suma no cubre los 12 meses completos.
            HistoriaIncompleta = primerMes is null || primerMes > inicioDeLosMoviles
        };
    }

    /// <summary>
    /// Acumulado y proyección del período de la próxima recategorización (MM-10, MM-11). Proyección = acumulado del
    /// período + promedio de los últimos 3 meses COMPLETOS (sin el mes en curso) × meses que faltan después del mes en
    /// curso hasta el cierre. «Completos» y «con datos» se miden desde el primer mes con comprobantes: un mes en cero
    /// después de ese primero es un dato real; los anteriores no existen y no promedian. Con menos de 3 meses de
    /// historia se promedian los disponibles; sin ninguno, el promedio es 0.
    /// </summary>
    private static (decimal Acumulado, decimal Proyeccion) Proyectar(
        DateOnly hoy,
        DateOnly mesActual,
        IReadOnlyList<IngresoMensualDto> ingresosMensuales,
        DateOnly? primeraFecha,
        out DateOnly cierre)
    {
        cierre = ReglasMonotributo.ProximaRecategorizacion(hoy);
        var (periodoDesde, _) = ReglasMonotributo.PeriodoEvaluado(cierre);

        var acumulado = ingresosMensuales
            .Where(m => new DateOnly(m.Anio, m.Mes, 1) >= periodoDesde)
            .Sum(m => m.Facturado);

        var primerMes = primeraFecha is DateOnly primera ? new DateOnly(primera.Year, primera.Month, 1) : (DateOnly?)null;
        var mesesCompletos = ingresosMensuales
            .Where(m =>
            {
                var mes = new DateOnly(m.Anio, m.Mes, 1);
                return mes < mesActual && mes >= mesActual.AddMonths(-MesesDelPromedio) && primerMes is not null && mes >= primerMes;
            })
            .ToList();

        var promedio = mesesCompletos.Count == 0 ? 0m : mesesCompletos.Sum(m => m.Facturado) / mesesCompletos.Count;
        var mesesRestantes = (cierre.Year * 12 + cierre.Month) - (hoy.Year * 12 + hoy.Month);

        return (acumulado, ReglasMonetarias.Redondear(acumulado + promedio * mesesRestantes));
    }

    /// <summary>
    /// Los 24 meses calendario desde <paramref name="inicio"/>, con 0 en los que no tienen comprobantes. Los importes se
    /// redondean recién acá, sobre la suma de cada mes.
    /// </summary>
    private static List<IngresoMensualDto> CompletarMeses(IReadOnlyList<IngresoMensualFila> filas, DateOnly inicio)
    {
        var porMes = filas.ToDictionary(f => (f.Anio, f.Mes), f => f.Importe);
        var meses = new List<IngresoMensualDto>(MesesDelGrafico);

        for (var i = 0; i < MesesDelGrafico; i++)
        {
            var mes = inicio.AddMonths(i);
            porMes.TryGetValue((mes.Year, mes.Month), out var importe);
            meses.Add(new IngresoMensualDto(mes.Year, mes.Month, ReglasMonetarias.Redondear(importe)));
        }

        return meses;
    }

    private static List<ParametroEvaluadoDto> EvaluarParametros(
        EscalaMonotributo escala,
        ResultadoCategoria correspondiente,
        decimal ingresos,
        decimal superficie,
        decimal energia,
        decimal alquileres)
    {
        // Cada parámetro se evalúa solo (los otros tres en 0) para saber qué categoría exige por sí mismo.
        return
        [
            Evaluar(escala, correspondiente, ParametroMonotributoEnum.Ingresos, ingresos, 0m, 0m, 0m),
            Evaluar(escala, correspondiente, ParametroMonotributoEnum.Superficie, 0m, superficie, 0m, 0m),
            Evaluar(escala, correspondiente, ParametroMonotributoEnum.Energia, 0m, 0m, energia, 0m),
            Evaluar(escala, correspondiente, ParametroMonotributoEnum.Alquileres, 0m, 0m, 0m, alquileres)
        ];
    }

    private static ParametroEvaluadoDto Evaluar(
        EscalaMonotributo escala,
        ResultadoCategoria correspondiente,
        ParametroMonotributoEnum parametro,
        decimal ingresos,
        decimal superficie,
        decimal energia,
        decimal alquileres)
    {
        var solo = ReglasMonotributo.DeterminarCategoria(escala, ingresos, superficie, energia, alquileres);
        var valor = parametro switch
        {
            ParametroMonotributoEnum.Ingresos => ingresos,
            ParametroMonotributoEnum.Superficie => superficie,
            ParametroMonotributoEnum.Energia => energia,
            _ => alquileres
        };

        return new ParametroEvaluadoDto(
            parametro,
            valor,
            solo.Letra,
            solo.Excluido,
            correspondiente.ParametroLimitante == parametro);
    }

    /// <summary>Meses cumplidos entre dos fechas: 01/08 → 01/02 son 6; 01/08 → 31/01 son 5.</summary>
    private static int MesesCumplidos(DateOnly desde, DateOnly hasta)
    {
        var meses = (hasta.Year - desde.Year) * 12 + hasta.Month - desde.Month;

        return hasta.Day < desde.Day ? Math.Max(meses - 1, 0) : Math.Max(meses, 0);
    }
}
