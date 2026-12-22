using System.Globalization;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Retail.Domain.Enums;
using Retail.Application.DTOs.Common;
using Retail.Application.DTOs.Listas;
using Retail.Infrastructure.Hardware;
using Retail.Infrastructure.Listas;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Listas;

/// <summary>
/// PDF de la lista de artículos (RF-30). QuestPDF comprime las páginas, así que el contenido se verifica sobre el
/// modelo intermedio <see cref="ContenidoListaPdf"/> y el exportador real se prueba solo para confirmar que escribe
/// un PDF válido sin cerrar el flujo.
/// </summary>
public class ExportadorListaPdfTests
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

    private static readonly TicketPrinterOptions Membrete = new()
    {
        NombreComercio = "LIBRERÍA RETAIL TEST",
        Direccion = "Calle Falsa 123"
    };

    [Fact]
    public async Task ExportarAsync_ListaValida_EscribePdfSinCerrarElFlujo()
    {
        // Arrange
        var exportador = new ExportadorListaPdf(Options.Create(Membrete));
        await using var flujo = new MemoryStream();

        // Act
        await exportador.ExportarAsync(CrearLista(), new DateOnly(2026, 11, 19), flujo);

        // Assert
        flujo.CanWrite.Should().BeTrue("el exportador no cierra el flujo recibido");
        var bytes = flujo.ToArray();
        bytes.Length.Should().BeGreaterThan(500);
        Encoding.ASCII.GetString(bytes, 0, 4).Should().Be("%PDF");
    }

    [Fact]
    public void Crear_ListaConArticuloNoDisponible_ImprimeSoloLosDisponiblesConLeyendaYTotal()
    {
        // Arrange
        var lista = CrearLista();

        // Act
        var contenido = ContenidoListaPdf.Crear(lista, new DateOnly(2026, 11, 19), Membrete);

        // Assert
        contenido.NombreComercio.Should().Be("LIBRERÍA RETAIL TEST");
        // FE-34: no es un documento fiscal; el CUIT vive en la base y no se imprime en el membrete.
        contenido.TodosLosTextos().Should().NotContain(texto => texto.Contains("CUIT") || texto.Contains("Responsable Inscripto"));
        contenido.Titulo.Should().Be("3.º Grado Colegio N");
        contenido.LeyendaPrecios.Should().Be("Precios al 19/11/2026, sujetos a modificación");

        var renglon = contenido.Renglones.Should().ContainSingle().Subject;
        renglon.Cantidad.Should().Be("3");
        renglon.Descripcion.Should().Be("Cuaderno rayado");
        renglon.PrecioUnitario.Should().Be(1200m.ToString("C0", Cultura));
        renglon.Subtotal.Should().Be(3600m.ToString("C0", Cultura));

        contenido.Total.Should().Be(3600m.ToString("C0", Cultura));
        contenido.Leyendas.Should().Equal("Documento no válido como factura");
        contenido.TodosLosTextos().Should().NotContain("Lápiz descatalogado");
    }

    [Fact]
    public async Task Crear_ListaConDescuentos_InformaLineaSubtotalYDescuentoGeneral()
    {
        var lista = CrearLista();
        var conDescuento = lista.Renglones[0] with
        {
            Descuento = new DescuentoDto(TipoDescuentoEnum.Monto, 600m),
            MontoDescuento = 600m,
            Subtotal = 3000m
        };

        var contenido = ContenidoListaPdf.Crear(
            lista with
            {
                Renglones = [conDescuento],
                Descuento = new DescuentoDto(TipoDescuentoEnum.Porcentaje, 10m),
                MontoDescuento = 300m,
                TotalEstimado = 2700m
            },
            new DateOnly(2026, 11, 19),
            Membrete);

        contenido.Renglones.Single().Descuento.Should().Be($"-{600m.ToString("C0", Cultura)}");
        contenido.Subtotal.Should().Be(3000m.ToString("C0", Cultura));
        contenido.Descuento.Should().Be($"-{300m.ToString("C0", Cultura)}");
        contenido.Total.Should().Be(2700m.ToString("C0", Cultura));

        await using var flujo = new MemoryStream();
        await new ExportadorListaPdf(Options.Create(Membrete)).ExportarAsync(
            lista with { Descuento = new DescuentoDto(TipoDescuentoEnum.Porcentaje, 10m), MontoDescuento = 300m },
            new DateOnly(2026, 11, 19),
            flujo);
        flujo.Length.Should().BeGreaterThan(0);
    }

    private static ListaDto CrearLista()
    {
        return new ListaDto
        {
            IdLista = 7,
            Nombre = "3.º Grado Colegio N",
            FechaModificacion = new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc),
            TotalEstimado = 3600m,
            Renglones =
            [
                new RenglonListaDto
                {
                    IdArticulo = 1,
                    Descripcion = "Cuaderno rayado",
                    Cantidad = 3,
                    PrecioActual = 1200m,
                    Subtotal = 3600m,
                    EstaDisponible = true
                },
                new RenglonListaDto
                {
                    IdArticulo = 2,
                    Descripcion = "Lápiz descatalogado",
                    Cantidad = 5,
                    PrecioActual = 100m,
                    Subtotal = 500m,
                    EstaDisponible = false
                }
            ]
        };
    }
}
