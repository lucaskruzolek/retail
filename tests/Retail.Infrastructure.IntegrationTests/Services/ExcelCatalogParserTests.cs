using FluentAssertions;
using MiniExcelLibs;
using Retail.Application.DTOs.Proveedores;
using Retail.Infrastructure.ExternalServices.Excel;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Services;

public class ExcelCatalogParserTests : IDisposable
{
    private readonly string _tempFilePath;
    private readonly string _tempCsvPath;

    public ExcelCatalogParserTests()
    {
        _tempFilePath = Path.Combine(Path.GetTempPath(), $"test_catalog_{Guid.NewGuid():N}.xlsx");
        _tempCsvPath = Path.ChangeExtension(_tempFilePath, ".csv");
    }

    public void Dispose()
    {
        foreach (var ruta in new[] { _tempFilePath, _tempCsvPath })
        {
            if (File.Exists(ruta))
            {
                try
                {
                    File.Delete(ruta);
                }
                catch
                {
                    // Ignorar si el archivo está retenido temporalmente por el SO
                }
            }
        }

        GC.SuppressFinalize(this);
    }

    private static MapeoColumnasDto Mapeo(string extension = ".xlsx", int filaEncabezado = 1, string? columnaCodigoBarras = null)
    {
        return new MapeoColumnasDto
        {
            IdProveedor = 1,
            ColumnaCodigo = "CODIGO",
            ColumnaDescripcion = "DETALLE",
            ColumnaPrecioCosto = "PRECIO",
            ColumnaCodigoBarras = columnaCodigoBarras,
            FilaEncabezado = filaEncabezado,
            ExtensionArchivo = extension
        };
    }

    private static async Task<ResultadoParseoCatalogoDto> ParsearAsync(string ruta, MapeoColumnasDto mapeo)
    {
        var parser = new ExcelCatalogParser();
        await using var stream = File.OpenRead(ruta);
        return await parser.ParsearCatalogoAsync(stream, mapeo, null, CancellationToken.None);
    }

    private async Task<ResultadoParseoCatalogoDto> ParsearCsvAsync(string contenido, MapeoColumnasDto? mapeo = null)
    {
        await File.WriteAllTextAsync(_tempCsvPath, contenido);
        return await ParsearAsync(_tempCsvPath, mapeo ?? Mapeo(".csv"));
    }

    /// <summary>
    /// Escribe una hoja XLSX sin encabezado automático: cada arreglo es una fila, tal como se vería en Excel.
    /// Una fila con todos sus valores nulos representa una fila en blanco.
    /// </summary>
    private async Task EscribirXlsxAsync(params object?[][] filas)
    {
        var hoja = filas
            .Select(fila => fila
                .Select((valor, indice) => (Columna: ((char)('A' + indice)).ToString(), Valor: valor))
                .ToDictionary(celda => celda.Columna, celda => celda.Valor))
            .ToList();

        await MiniExcel.SaveAsAsync(_tempFilePath, hoja, printHeader: false);
    }

    [Fact]
    public async Task ParsearCatalogoAsync_ConColumnaObligatoriaInexistente_LanzaInvalidDataExceptionConColumnasEncontradas()
    {
        // Arrange
        var filas = new[]
        {
            new { SKU = "A1", TITLE = "Producto 1", COST = 100m }
        };
        await MiniExcel.SaveAsAsync(_tempFilePath, filas);

        // Act
        var accion = () => ParsearAsync(_tempFilePath, Mapeo());

        // Assert
        await accion.Should().ThrowAsync<InvalidDataException>()
            .WithMessage("*'CODIGO'*SKU, TITLE, COST*");
    }

    [Fact]
    public async Task ParsearCatalogoAsync_ConCsvYPreciosEnTextoEsAr_LeeElArchivoYInterpretaLosImportes()
    {
        // Act
        var resultado = await ParsearCsvAsync(
            "CODIGO,DETALLE,PRECIO\n" +
            "A1,Libro uno,\"1.500\"\n" +
            "A2,Libro dos,\"1,50\"\n" +
            "A3,Libro tres,\"1.234,56\"\n");

        // Assert
        resultado.Items.Select(i => i.PrecioCosto).Should().Equal(1500m, 1.5m, 1234.56m);
    }

    [Fact]
    public async Task ParsearCatalogoAsync_ConFilaEncabezadoEnFila3_IgnoraLasFilasDeTituloYNumeraComoExcel()
    {
        // Arrange: título en la fila 1, fila 2 en blanco, encabezado en la fila 3
        await EscribirXlsxAsync(
            new object?[] { "DISTRIBUIDORA SUR - Lista octubre", null, null },
            new object?[] { null, null, null },
            new object?[] { "CODIGO", "DETALLE", "PRECIO" },
            new object?[] { "BIC-AZ", "Birome azul", 5000m },
            new object?[] { "SOB-100", "Sobre manila", 3000m });

        // Act
        var resultado = await ParsearAsync(_tempFilePath, Mapeo(filaEncabezado: 3));

        // Assert
        resultado.Items.Select(i => (i.NumeroFila, i.CodigoProveedor))
            .Should().Equal((4, "BIC-AZ"), (5, "SOB-100"));
        resultado.FilasDescartadas.Should().BeEmpty();
    }

    [Fact]
    public async Task ParsearCatalogoAsync_ConFilaEnBlancoIntermediaEnXlsx_ConservaElNumeroDeFilaReal()
    {
        // Arrange
        await EscribirXlsxAsync(
            new object?[] { "CODIGO", "DETALLE", "PRECIO" },
            new object?[] { "A1", "Libro uno", 100m },
            new object?[] { null, null, null },
            new object?[] { "A2", "Libro dos", 200m });

        // Act
        var resultado = await ParsearAsync(_tempFilePath, Mapeo());

        // Assert
        resultado.Items.Select(i => i.NumeroFila).Should().Equal(2, 4);
        resultado.FilasDescartadas.Should().BeEmpty("una fila completamente vacía no es un error");
    }

    [Fact]
    public async Task ParsearCatalogoAsync_ConFilaEnBlancoIntermediaEnCsv_ConservaElNumeroDeFilaReal()
    {
        // Act
        var resultado = await ParsearCsvAsync(
            "CODIGO,DETALLE,PRECIO\n" +
            "A1,Libro uno,100\n" +
            ",,\n" +
            "A2,Libro dos,200\n");

        // Assert
        resultado.Items.Select(i => i.NumeroFila).Should().Equal(2, 4);
    }

    [Fact]
    public async Task ParsearCatalogoAsync_ConDatosInvalidos_ReportaMotivoYNumeroDeFila()
    {
        // Act
        var resultado = await ParsearCsvAsync(
            "CODIGO,DETALLE,PRECIO\n" +
            ",Sin código,100\n" +
            "A2,,100\n" +
            "A3,Sin precio,\n" +
            "A4,Precio ilegible,abc\n" +
            "A5,Precio negativo,-5\n" +
            "A6,Válido,10\n");

        // Assert
        resultado.Items.Should().ContainSingle().Which.CodigoProveedor.Should().Be("A6");
        resultado.FilasDescartadas.Should().HaveCount(5);
        resultado.FilasDescartadas[0].Should().StartWith("Fila 2:").And.Contain("código");
        resultado.FilasDescartadas[1].Should().StartWith("Fila 3:").And.Contain("descripción");
        resultado.FilasDescartadas[2].Should().StartWith("Fila 4:").And.Contain("vacío");
        resultado.FilasDescartadas[3].Should().StartWith("Fila 5:").And.Contain("'abc'");
        resultado.FilasDescartadas[4].Should().StartWith("Fila 6:").And.Contain("negativo");
    }

    [Fact]
    public async Task ParsearCatalogoAsync_ConEncabezadosConAcentosMayusculasYEspacios_ResuelveLasColumnas()
    {
        // Arrange: la planilla usa "Código", "Detallé" y " precio " pero el mapeo dice CODIGO, DETALLE y PRECIO
        var mapeo = Mapeo(".csv");

        // Act
        var resultado = await ParsearCsvAsync(
            "Código,Detallé, precio \n" +
            "A1,Libro uno,100\n",
            mapeo);

        // Assert
        resultado.Items.Should().ContainSingle().Which.CodigoProveedor.Should().Be("A1");
    }

    [Fact]
    public async Task ParsearCatalogoAsync_ConColumnaCodigoBarrasInexistente_ImportaSinCodigoDeBarras()
    {
        // Act: el mapeo pide EAN, pero la planilla no tiene esa columna (es opcional)
        var resultado = await ParsearCsvAsync(
            "CODIGO,DETALLE,PRECIO\n" +
            "A1,Libro uno,100\n",
            Mapeo(".csv", columnaCodigoBarras: "EAN"));

        // Assert
        resultado.Items.Should().ContainSingle().Which.CodigoBarras.Should().BeNull();
    }

    [Fact]
    public async Task ParsearCatalogoAsync_ConColumnasDeClasificacionMapeadas_LeeRubroCategoriaYMarca()
    {
        // Act: la celda vacía de marca queda nula (Track 6.6, M-12)
        var resultado = await ParsearCsvAsync(
            "CODIGO,DETALLE,PRECIO,RUBRO,FAMILIA,MARCA\n" +
            "A1,Cuaderno uno,100,Escolar,Cuadernos T/D,Rivadavia\n" +
            "A2,Cuaderno dos,100,Escolar,Cuadernos T/D,\n",
            Mapeo(".csv") with { ColumnaRubro = "Rubro", ColumnaCategoria = "familia", ColumnaMarca = "MARCA" });

        // Assert
        resultado.Items.Select(i => (i.RubroProveedor, i.CategoriaProveedor, i.MarcaProveedor)).Should().Equal(
            ("Escolar", "Cuadernos T/D", "Rivadavia"),
            ("Escolar", "Cuadernos T/D", null));
    }

    [Fact]
    public async Task ParsearCatalogoAsync_ConColumnasDeClasificacionInexistentesONoMapeadas_ImportaSinEsosDatos()
    {
        // Act: el mapeo pide RUBRO (la planilla no lo tiene) y no mapea MARCA (la planilla sí la tiene)
        var resultado = await ParsearCsvAsync(
            "CODIGO,DETALLE,PRECIO,MARCA\n" +
            "A1,Libro uno,100,Kapelusz\n",
            Mapeo(".csv") with { ColumnaRubro = "RUBRO" });

        // Assert
        var item = resultado.Items.Should().ContainSingle().Subject;
        item.RubroProveedor.Should().BeNull();
        item.CategoriaProveedor.Should().BeNull();
        item.MarcaProveedor.Should().BeNull();
    }

    [Fact]
    public async Task ParsearCatalogoAsync_ConFilaEncabezadoPosteriorAlFinDeLaPlanilla_LanzaInvalidDataException()
    {
        // Act
        var accion = () => ParsearCsvAsync(
            "CODIGO,DETALLE,PRECIO\n" +
            "A1,Libro uno,100\n",
            Mapeo(".csv", filaEncabezado: 10));

        // Assert
        await accion.Should().ThrowAsync<InvalidDataException>().WithMessage("*fila de encabezado 10*");
    }

    [Fact]
    public async Task ParsearCatalogoAsync_ConSoloLaFilaDeEncabezado_DevuelveListasVaciasSinError()
    {
        // Act
        var resultado = await ParsearCsvAsync("CODIGO,DETALLE,PRECIO\n");

        // Assert
        resultado.Items.Should().BeEmpty();
        resultado.FilasDescartadas.Should().BeEmpty();
    }

    [Fact]
    public async Task ParsearCatalogoAsync_ConFilaEncabezadoMenorA1_LanzaArgumentOutOfRangeException()
    {
        // Act
        var accion = () => ParsearCsvAsync(
            "CODIGO,DETALLE,PRECIO\n" +
            "A1,Libro uno,100\n",
            Mapeo(".csv", filaEncabezado: 0));

        // Assert
        await accion.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }
}
