using Retail.Application.DTOs.Monotributo;
using Retail.Domain.Enums;

namespace Retail.App.UnitTests.Snapshots;

/// <summary>
/// Situaciones de muestra del monitor del monotributo (Módulo 5.7) para las pruebas de humo y las capturas de
/// <c>MonotributoView</c> y de la franja del tablero. Hoy es el 15/11/2026; los topes son los de la escala de ARCA de 2025
/// redondeados, que alcanzan para ilustrar las proporciones.
/// </summary>
internal static class DatosDeMuestraMonotributo
{
    public static readonly DateOnly Hoy = new(2026, 11, 15);

    private static readonly (char Letra, decimal Tope, decimal Superficie, decimal Energia, decimal Alquileres)[] s_categorias =
    [
        ('A', 10_277_988m, 30m, 3_330m, 2_446_000m),
        ('B', 15_058_448m, 45m, 5_000m, 2_446_000m),
        ('C', 21_113_697m, 60m, 6_700m, 3_424_000m),
        ('D', 26_212_853m, 85m, 10_000m, 3_424_000m),
        ('E', 30_833_964m, 110m, 13_000m, 4_402_000m),
        ('F', 38_642_048m, 150m, 16_500m, 4_402_000m),
        ('G', 46_211_109m, 200m, 20_000m, 5_380_000m),
        ('H', 70_113_407m, 200m, 20_000m, 5_380_000m),
        ('I', 78_479_212m, 200m, 20_000m, 5_380_000m),
        ('J', 89_872_640m, 200m, 20_000m, 5_380_000m),
        ('K', 108_357_084m, 200m, 20_000m, 5_380_000m)
    ];

    /// <summary>En orden: categoría C declarada con el 70 % del tope, historia completa y sin alertas.</summary>
    public static SituacionMonotributoDto Ok()
    {
        return Crear('C', 14_800_000m, NivelAlertaMonotributoEnum.Ok, 'C', historiaIncompleta: false);
    }

    /// <summary>Atención: categoría D declarada al 85 % del tope y con solo ocho meses de comprobantes.</summary>
    public static SituacionMonotributoDto AtencionConHistoriaIncompleta()
    {
        return Crear('D', 22_400_000m, NivelAlertaMonotributoEnum.Atencion, 'D', historiaIncompleta: true);
    }

    /// <summary>
    /// Riesgo de exclusión: categoría J declarada con el 113 % de su tope; los cobros electrónicos superan lo facturado,
    /// las compras alcanzaron el límite y hay artículos sobre el precio máximo.
    /// </summary>
    public static SituacionMonotributoDto RiesgoExclusionConAlertas()
    {
        return Crear('J', 101_500_000m, NivelAlertaMonotributoEnum.RiesgoExclusion, 'K', historiaIncompleta: false, conAlertas: true);
    }

    public static SituacionMonotributoDto NoAplica()
    {
        return new SituacionMonotributoDto { Hoy = Hoy, Aplica = false, MotivoNoAplica = "Responsable Inscripto" };
    }

    public static SituacionMonotributoDto SinEscala()
    {
        return new SituacionMonotributoDto { Hoy = Hoy, Aplica = true, TienePerfil = true, HayEscala = false, CategoriaDeclarada = 'C' };
    }

    /// <summary>Ok pero con la escala desactualizada (la franja del tablero avisa solo de la escala).</summary>
    public static SituacionMonotributoDto OkConEscalaVieja()
    {
        return Ok() with { EscalaDesactualizada = true, MesesDeAntiguedadEscala = 8 };
    }

    private static SituacionMonotributoDto Crear(
        char declarada,
        decimal ingresos12Meses,
        NivelAlertaMonotributoEnum nivel,
        char corresponde,
        bool historiaIncompleta,
        bool conAlertas = false)
    {
        var tope = s_categorias.First(c => c.Letra == declarada).Tope;
        var mensuales = Mensuales(ingresos12Meses, historiaIncompleta);
        var topeK = s_categorias[^1].Tope;

        return new SituacionMonotributoDto
        {
            Hoy = Hoy,
            Aplica = true,
            TienePerfil = true,
            HayEscala = true,
            Escala = new EscalaMonotributoDto
            {
                Id = 1,
                VigenteDesde = new DateOnly(2026, 8, 1),
                Fuente = "ARCA - Régimen simplificado",
                PrecioUnitarioMaximo = 649_090m,
                PorcentajeComprasExclusion = conAlertas ? 80m : null,
                Categorias = s_categorias.Select(c => new CategoriaMonotributoDto(c.Letra, c.Tope, c.Superficie, c.Energia, c.Alquileres)).ToList()
            },
            CategoriaDeclarada = declarada,
            CategoriaCorrespondiente = new ResultadoCategoriaDto(corresponde, false, ParametroMonotributoEnum.Ingresos),
            Nivel = nivel,
            Ventana12MesesDesde = new DateOnly(2025, 12, 1),
            Ingresos12Meses = ingresos12Meses,
            TopeCategoriaDeclarada = tope,
            PorcentajeDelTope = Math.Round(ingresos12Meses / tope * 100m, 2),
            IngresosMensuales = mensuales,
            CierreSemestre = new DateOnly(2026, 12, 31),
            VencimientoTramite = new DateOnly(2027, 2, 5),
            PeriodoDesde = new DateOnly(2026, 1, 1),
            PeriodoHasta = new DateOnly(2026, 12, 31),
            AcumuladoPeriodo = mensuales.Where(m => m.Anio == 2026).Sum(m => m.Facturado),
            ProyeccionPeriodo = Math.Round(ingresos12Meses * 1.04m),
            CategoriaProyectada = new ResultadoCategoriaDto(corresponde, false, ParametroMonotributoEnum.Ingresos),
            CobrosElectronicos12Meses = conAlertas ? ingresos12Meses * 1.18m : ingresos12Meses * 0.55m,
            VendidoSinFacturar12Meses = conAlertas ? 6_800_000m : 1_350_000m,
            AlertaCoherencia = conAlertas,
            ControlComprasActivo = conAlertas,
            Compras12Meses = conAlertas ? 90_400_000m : 0m,
            LimiteCompras = conAlertas ? topeK * 0.8m : 0m,
            AlertaCompras = conAlertas,
            PrecioUnitarioMaximo = 649_090m,
            CantidadArticulosSobrePrecioMaximo = conAlertas ? 12 : 0,
            ArticulosSobrePrecioMaximo = conAlertas
                ? Enumerable.Range(1, 12)
                    .Select(i => new ArticuloSobrePrecioMaximoDto(i, $"779{i:D10}", $"Enciclopedia ilustrada de colección, tomo {i}", 700_000m + (i * 38_500m)))
                    .ToList()
                : [],
            Parametros =
            [
                new ParametroEvaluadoDto(ParametroMonotributoEnum.Ingresos, ingresos12Meses, corresponde, false, true),
                new ParametroEvaluadoDto(ParametroMonotributoEnum.Superficie, 48m, 'B', false, false),
                new ParametroEvaluadoDto(ParametroMonotributoEnum.Energia, 5_400m, 'C', false, false),
                new ParametroEvaluadoDto(ParametroMonotributoEnum.Alquileres, 2_100_000m, 'A', false, false)
            ],
            PrimerMesConDatosFiscales = historiaIncompleta ? new DateOnly(2026, 4, 1) : new DateOnly(2024, 6, 1),
            HistoriaIncompleta = historiaIncompleta
        };
    }

    // 24 meses (dic 2024 a nov 2026) con estacionalidad de librería; los últimos 12 suman los ingresos pedidos. Con
    // historia incompleta, los meses anteriores a abril de 2026 valen 0.
    private static List<IngresoMensualDto> Mensuales(decimal ingresos12Meses, bool historiaIncompleta)
    {
        decimal[] peso = [1.0m, 0.7m, 0.8m, 1.5m, 1.2m, 0.9m, 0.8m, 0.9m, 1.0m, 1.0m, 1.1m, 1.4m];
        var suma = peso.Sum();
        var inicio = new DateOnly(2024, 12, 1);
        var meses = new List<IngresoMensualDto>();

        for (var i = 0; i < 24; i++)
        {
            var mes = inicio.AddMonths(i);
            var factor = peso[(mes.Month + 11) % 12];
            var importe = i >= 12
                ? Math.Round(ingresos12Meses * factor / suma)
                : Math.Round(ingresos12Meses * 0.8m * factor / suma);

            if (historiaIncompleta && mes < new DateOnly(2026, 4, 1))
            {
                importe = 0m;
            }

            meses.Add(new IngresoMensualDto(mes.Year, mes.Month, importe));
        }

        return meses;
    }
}
