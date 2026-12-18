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

    private static readonly (char Letra, decimal Tope)[] s_categorias =
    [
        ('A', 10_277_988m),
        ('B', 15_058_448m),
        ('C', 21_113_697m),
        ('D', 26_212_853m),
        ('E', 30_833_964m),
        ('F', 38_642_048m),
        ('G', 46_211_109m),
        ('H', 70_113_407m),
        ('I', 78_479_212m),
        ('J', 89_872_640m),
        ('K', 108_357_084m)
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
                Categorias = s_categorias.Select(c => new CategoriaMonotributoDto(c.Letra, c.Tope)).ToList()
            },
            CategoriaDeclarada = declarada,
            CategoriaCorrespondiente = new ResultadoCategoriaDto(corresponde, false),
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
            CategoriaProyectada = new ResultadoCategoriaDto(corresponde, false),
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

    /// <summary>
    /// "Compras y facturación" (MM-27) por mes, de diciembre de 2025 a noviembre de 2026 (en curso): la compra de
    /// temporada de febrero supera lo facturado, marzo la compensa y noviembre está incompleto.
    /// </summary>
    public static ComprasFacturacionDto ComprasFacturacion(bool incluirRemitos = false)
    {
        (int Mes, decimal Facturado, decimal Compras)[] meses =
        [
            (12, 1_650_000m, 900_000m), (1, 900_000m, 600_000m), (2, 1_350_000m, 3_900_000m), (3, 2_950_000m, 950_000m),
            (4, 1_300_000m, 700_000m), (5, 1_150_000m, 650_000m), (6, 1_100_000m, 600_000m), (7, 1_050_000m, 700_000m),
            (8, 1_200_000m, 750_000m), (9, 1_150_000m, 650_000m), (10, 1_250_000m, 800_000m), (11, 600_000m, 750_000m)
        ];

        var filas = meses
            .Select(m =>
            {
                var relacion = Math.Round(m.Compras / m.Facturado * 100m, 2);
                var estado = relacion > 100m ? EstadoRelacionComprasEnum.SuperaUmbral : EstadoRelacionComprasEnum.Ok;
                return new ComprasFacturacionFilaDto(
                    new DateOnly(m.Mes == 12 ? 2025 : 2026, m.Mes, 1),
                    m.Facturado,
                    m.Compras,
                    incluirRemitos ? Math.Round(m.Compras * 0.15m) : 0m,
                    relacion,
                    estado,
                    Parcial: m.Mes == 11);
            })
            .ToList();
        var totalFacturado = filas.Sum(f => f.Facturado);
        var totalCompras = filas.Sum(f => f.ComprasFacturadas);

        return new ComprasFacturacionDto
        {
            GeneradoEl = new DateTime(2026, 11, 15, 12, 0, 0),
            Filtro = new FiltroComprasFacturacionDto
            {
                Desde = new DateOnly(2025, 12, 1),
                Hasta = Hoy,
                IncluirRemitos = incluirRemitos
            },
            Filas = filas,
            TotalFacturado = totalFacturado,
            TotalComprasFacturadas = totalCompras,
            TotalRemitos = filas.Sum(f => f.Remitos),
            RelacionTotal = Math.Round(totalCompras / totalFacturado * 100m, 2),
            EstadoTotal = EstadoRelacionComprasEnum.Ok,
            PeriodosConAlerta = filas.Count(f => f.Estado == EstadoRelacionComprasEnum.SuperaUmbral),
            CategoriaDeclarada = 'C'
        };
    }
}
