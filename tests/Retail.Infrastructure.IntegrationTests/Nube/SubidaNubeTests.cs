using System.Net;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Retail.Application.Exceptions;
using Retail.Infrastructure.IntegrationTests.TestData;
using Retail.Infrastructure.Nube;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Nube;

/// <summary>Subida de la base a la nube contra SQL Server, con la API de la nube simulada.</summary>
public sealed class SubidaNubeTests : ListasPruebaBase, IDisposable
{
    private readonly NubeEnMemoria _nube = new();
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), $"nube_{Guid.NewGuid():N}");

    public SubidaNubeTests()
        : base("Nube")
    {
    }

    public void Dispose()
    {
        _nube.Dispose();
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, recursive: true);
        }
    }

    [Fact]
    public async Task SubirAsync_PrimeraVez_SubeLasFilasSinCredencialesYRegistraLaFecha()
    {
        var articulo = await SembrarArticuloAsync("Cuaderno \"ñandú\"", 1500.50m);

        var resultado = await CrearSubida().SubirAsync(completa: false);

        resultado.TablasConError.Should().BeEmpty();
        var fila = _nube.Tablas["articulos"][$"{articulo.Id}"];
        fila["descripcion"]!.GetValue<string>().Should().Be("Cuaderno \"ñandú\"");
        fila["precio_venta"]!.GetValue<decimal>().Should().Be(1500.50m);
        fila["es_servicio"]!.GetValue<bool>().Should().BeFalse();
        fila.ContainsKey("deleted_at").Should().BeTrue("los nulos también viajan: si no, una fila no se podría restaurar");
        _nube.Tablas["usuarios"].Values.Should().NotBeEmpty().And.OnlyContain(u => !u.ContainsKey("password_hash"));
        _nube.Tablas["sincronizaciones"]["articulos"]["filas"]!.GetValue<int>().Should().Be(1);
    }

    [Fact]
    public async Task SubirAsync_SegundaVez_EnviaSoloLoQueCambio()
    {
        var modificado = await SembrarArticuloAsync("Cuaderno", 1000m);
        await SembrarArticuloAsync("Lápiz", 300m);
        await CrearSubida().SubirAsync(completa: false);
        _nube.Pedidos.Clear();

        modificado.StockActual = 7;
        await Contexto.SaveChangesAsync();
        var resultado = await CrearSubida().SubirAsync(completa: false);

        resultado.FilasSubidas.Should().Be(1);
        _nube.Pedidos.Should().HaveCount(2, "una fila de artículos y la fecha de sincronización");
        _nube.Tablas["articulos"][$"{modificado.Id}"]["stock_actual"]!.GetValue<int>().Should().Be(7);
    }

    [Fact]
    public async Task SubirAsync_FilaQueYaNoExiste_LaQuitaDeLaCopia()
    {
        var articulo = await SembrarArticuloAsync("Cuaderno", 1000m);
        await CrearSubida().SubirAsync(completa: false);

        // Un borrado físico ocurre al restaurar una copia de seguridad anterior al alta.
        await Contexto.Database.ExecuteSqlAsync($"DELETE FROM ARTICULOS WHERE id_articulo = {articulo.Id}");
        var resultado = await CrearSubida().SubirAsync(completa: false);

        resultado.FilasBorradas.Should().Be(1);
        _nube.Tablas["articulos"].Should().BeEmpty();
    }

    [Fact]
    public async Task SubirAsync_CorteAMitadDeCamino_RetomaLoQueFaltaba()
    {
        await SembrarArticuloAsync("Cuaderno", 1000m);
        _nube.Interceptar = r => r.RequestUri!.AbsolutePath.EndsWith("/usuarios", StringComparison.Ordinal) ? throw new HttpRequestException("corte") : null;
        await CrearSubida().Invoking(s => s.SubirAsync(completa: false)).Should().ThrowAsync<NubeNoDisponibleException>();
        _nube.Interceptar = null;
        _nube.Pedidos.Clear();

        await CrearSubida().SubirAsync(completa: false);

        _nube.Pedidos.Should().NotContain(p => p.Recurso.StartsWith("articulos", StringComparison.Ordinal), "ya se había confirmado");
        _nube.Tablas["usuarios"].Should().NotBeEmpty();
    }

    [Fact]
    public async Task SubirAsync_LaNubeRechazaUnaTabla_ActualizaLasDemasYLoInforma()
    {
        await SembrarArticuloAsync("Cuaderno", 1000m);
        _nube.Interceptar = r => r.RequestUri!.AbsolutePath.EndsWith("/articulos", StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("columna desconocida") }
            : null;

        var resultado = await CrearSubida().SubirAsync(completa: false);

        resultado.TablasConError.Should().Equal("ARTICULOS");
        _nube.Tablas["usuarios"].Should().NotBeEmpty();
        _nube.Tablas["sincronizaciones"].Should().NotContainKey("articulos");
    }

    [Fact]
    public async Task SubirAsync_Completa_QuitaLoQueSobrabaEnLaNube()
    {
        await SembrarArticuloAsync("Cuaderno", 1000m);
        await CrearSubida().SubirAsync(completa: false);
        _nube.Tablas["articulos"]["999"] = new JsonObject();

        await CrearSubida().SubirAsync(completa: true);

        _nube.Tablas["articulos"].Should().ContainSingle().Which.Key.Should().NotBe("999");
    }

    [Fact]
    public async Task SubirAsync_ConOtraSubidaEnCurso_NoEmpieza()
    {
        Directory.CreateDirectory(_carpeta);
        await using var otra = new FileStream(RutaEstado + ".lock", FileMode.Create, FileAccess.ReadWrite, FileShare.None);

        await CrearSubida().Invoking(s => s.SubirAsync(completa: false)).Should().ThrowAsync<NubeNoDisponibleException>();

        _nube.Pedidos.Should().BeEmpty();
    }

    private string RutaEstado => Path.Combine(_carpeta, SubidaNube.NombreArchivoEstado);

    private SubidaNube CrearSubida()
    {
        return new SubidaNube(Contexto, _nube.CrearCliente(), NullLogger<SubidaNube>.Instance, RutaEstado);
    }
}
