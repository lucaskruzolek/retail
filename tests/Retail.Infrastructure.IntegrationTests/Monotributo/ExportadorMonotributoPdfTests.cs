using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Retail.Application.DTOs.Monotributo;
using Retail.Domain.Enums;
using Retail.Infrastructure.Hardware;
using Retail.Infrastructure.Monotributo;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Monotributo;

/// <summary>PDF del monitor del monotributo (MM-20): genera un documento válido para cada estado, sin cerrar el flujo.</summary>
public class ExportadorMonotributoPdfTests
{
    private static readonly TicketPrinterOptions Membrete = new() { NombreComercio = "LIBRERÍA RETAIL TEST", Direccion = "Calle Falsa 123" };

    private static SituacionMonotributoDto SituacionCompleta()
    {
        var categorias = "ABCDEFGHIJK".Select((letra, i) => new CategoriaMonotributoDto(letra, 1_000_000m * (i + 1), 30m, 3_000m, 500_000m)).ToList();
        var meses = Enumerable.Range(0, 24).Select(i => new IngresoMensualDto(2024 + ((11 + i) / 12), ((11 + i) % 12) + 1, 500_000m + (i * 10_000m))).ToList();

        return new SituacionMonotributoDto
        {
            Hoy = new DateOnly(2026, 11, 15),
            Aplica = true,
            HayEscala = true,
            TienePerfil = true,
            Escala = new EscalaMonotributoDto { Id = 1, VigenteDesde = new DateOnly(2026, 8, 1), Fuente = "ARCA", PrecioUnitarioMaximo = 649_090m, Categorias = categorias },
            CategoriaDeclarada = 'C',
            CategoriaCorrespondiente = new ResultadoCategoriaDto('D', false, ParametroMonotributoEnum.Ingresos),
            Nivel = NivelAlertaMonotributoEnum.SuperaCategoria,
            Ingresos12Meses = 3_500_000m,
            TopeCategoriaDeclarada = 3_000_000m,
            PorcentajeDelTope = 116.67m,
            IngresosMensuales = meses,
            CierreSemestre = new DateOnly(2026, 12, 31),
            VencimientoTramite = new DateOnly(2027, 2, 5),
            PeriodoDesde = new DateOnly(2026, 1, 1),
            PeriodoHasta = new DateOnly(2026, 12, 31),
            CategoriaProyectada = new ResultadoCategoriaDto('D', false, ParametroMonotributoEnum.Ingresos),
            AlertaCoherencia = true,
            ControlComprasActivo = true,
            HistoriaIncompleta = true,
            PrimerMesConDatosFiscales = new DateOnly(2026, 3, 1),
            Parametros = [new ParametroEvaluadoDto(ParametroMonotributoEnum.Ingresos, 3_500_000m, 'D', false, true)]
        };
    }

    [Fact]
    public async Task ExportarAsync_SituacionCompleta_EscribePdfEnUnArchivoTemporalSinCerrarElFlujo()
    {
        var exportador = new ExportadorMonotributoPdf(Options.Create(Membrete));
        var ruta = Path.Combine(Path.GetTempPath(), $"monotributo-{Guid.NewGuid():N}.pdf");

        try
        {
            await using (var flujo = File.Create(ruta))
            {
                await exportador.ExportarAsync(SituacionCompleta(), flujo);
                flujo.CanWrite.Should().BeTrue("el exportador no cierra el flujo recibido");
            }

            File.Exists(ruta).Should().BeTrue();
            var bytes = await File.ReadAllBytesAsync(ruta);
            bytes.Length.Should().BeGreaterThan(1000);
            Encoding.ASCII.GetString(bytes, 0, 4).Should().Be("%PDF");
        }
        finally
        {
            File.Delete(ruta);
        }
    }

    [Fact]
    public async Task ExportarAsync_NoAplica_EscribeUnPdfConElMensaje()
    {
        var exportador = new ExportadorMonotributoPdf(Options.Create(Membrete));
        await using var flujo = new MemoryStream();

        await exportador.ExportarAsync(new SituacionMonotributoDto { Hoy = new DateOnly(2026, 11, 15), Aplica = false }, flujo);

        flujo.Length.Should().BeGreaterThan(500);
    }

    [Fact]
    public async Task ExportarAsync_DestinoSoloLectura_LanzaArgumentException()
    {
        var exportador = new ExportadorMonotributoPdf(Options.Create(Membrete));
        await using var flujo = new MemoryStream(new byte[10], writable: false);

        var accion = () => exportador.ExportarAsync(SituacionCompleta(), flujo);

        await accion.Should().ThrowAsync<ArgumentException>();
    }
}
