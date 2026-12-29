using System.Diagnostics;
using FluentAssertions;
using MiniExcelLibs;
using Retail.Application.DTOs.Proveedores;
using Retail.Infrastructure.ExternalServices.Excel;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Services;

/// <summary>
/// El reloj y <see cref="GC.GetTotalMemory"/> miden todo el proceso: con otras pruebas en paralelo el resultado depende
/// de la carga. Esta colección corre sola.
/// </summary>
[CollectionDefinition(Nombre, DisableParallelization = true)]
public sealed class MedicionAisladaCollection
{
    public const string Nombre = "Medicion aislada";
}

[Collection(MedicionAisladaCollection.Nombre)]
[Trait("Category", "Rendimiento")]
public sealed class ExcelCatalogParserRendimientoTests : IDisposable
{
    private readonly string _tempFilePath = Path.Combine(Path.GetTempPath(), $"test_catalog_{Guid.NewGuid():N}.xlsx");

    public void Dispose()
    {
        if (File.Exists(_tempFilePath))
        {
            File.Delete(_tempFilePath);
        }
    }

    [Fact]
    public async Task ParsearCatalogoAsync_Con5000Filas_ProcesaEnMenosDe3SegundosYConConsumoBajoDeMemoria()
    {
        // Arrange: Generar archivo Excel sintético con 5,000 registros
        const int totalFilas = 5000;
        var filas = new List<Dictionary<string, object?>>(totalFilas);

        for (var i = 1; i <= totalFilas; i++)
        {
            filas.Add(new Dictionary<string, object?>
            {
                { "CODIGO", $"ART-{i:D5}" },
                { "DETALLE", $"Artículo de Prueba {i}" },
                { "PRECIO_COSTO", 150.75m + i },
                { "EAN13", $"779{i:D10}" }
            });
        }

        await MiniExcel.SaveAsAsync(_tempFilePath, filas);

        var parser = new ExcelCatalogParser();
        var mapeo = new MapeoColumnasDto
        {
            IdProveedor = 1,
            ColumnaCodigo = "CODIGO",
            ColumnaDescripcion = "DETALLE",
            ColumnaPrecioCosto = "PRECIO_COSTO",
            ColumnaCodigoBarras = "EAN13"
        };

        var reportesProgreso = 0;
        var progress = new Progress<int>(_ => reportesProgreso++);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        var memoriaInicial = GC.GetTotalMemory(forceFullCollection: true);

        var stopwatch = Stopwatch.StartNew();

        // Act: Streaming con consumo diferido
        ResultadoParseoCatalogoDto resultado;
        await using (var stream = File.OpenRead(_tempFilePath))
        {
            resultado = await parser.ParsearCatalogoAsync(stream, mapeo, progress, CancellationToken.None);
        }

        stopwatch.Stop();
        // Se mide lo retenido: sin recolectar, el delta incluye basura pendiente y varía con el momento del GC.
        var memoriaFinal = GC.GetTotalMemory(forceFullCollection: true);
        var deltaMemoriaMb = (memoriaFinal - memoriaInicial) / (1024.0 * 1024.0);

        // Assert (RNF-02: < 3s para 5,000 filas; RNF-03: consumo eficiente de RAM)
        var itemsLeidos = resultado.Items;
        itemsLeidos.Should().HaveCount(totalFilas);
        resultado.FilasDescartadas.Should().BeEmpty();
        itemsLeidos[0].NumeroFila.Should().Be(2, "la fila 1 es el encabezado");
        itemsLeidos[0].CodigoProveedor.Should().Be("ART-00001");
        itemsLeidos[0].Descripcion.Should().Be("Artículo de Prueba 1");
        itemsLeidos[0].PrecioCosto.Should().Be(151.75m);
        itemsLeidos[0].CodigoBarras.Should().Be("7790000000001");

        itemsLeidos[totalFilas - 1].CodigoProveedor.Should().Be($"ART-{totalFilas:D5}");
        itemsLeidos[totalFilas - 1].NumeroFila.Should().Be(totalFilas + 1);

        stopwatch.ElapsedMilliseconds.Should().BeLessThan(3000, "el procesamiento streaming con MiniExcel debe ser sub-3s");
        deltaMemoriaMb.Should().BeLessThan(50, "el streaming diferido no debe retener decenas de megabytes en memoria");
    }
}
