using System.Net;
using System.Text.Json.Nodes;
using FluentAssertions;
using Retail.Application.DTOs.Nube;
using Retail.Application.Exceptions;
using Retail.Infrastructure.Nube;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Nube;

public sealed class BandejaNubeTests : IDisposable
{
    private readonly NubeEnMemoria _nube = new();
    private readonly BandejaNube _sut;

    public BandejaNubeTests()
    {
        _sut = new BandejaNube(_nube.CrearCliente());
    }

    public void Dispose()
    {
        _nube.Dispose();
    }

    [Fact]
    public async Task ObtenerPresupuestosAsync_RespuestaDeLaNube_LeeFechasImportesYRenglones()
    {
        HttpRequestMessage? pedido = null;
        _nube.Interceptar = r =>
        {
            pedido = r;
            return Responder(HttpStatusCode.OK, """
                [{"id":"5b0a4b52-6c4f-4f0e-9f0e-0d3b0a6f1c11","titulo":null,"id_cliente":3,"fecha_emision":"2026-10-02T01:30:00.123456+00:00",
                  "fecha_vencimiento":"2026-10-16","total":200.50,
                  "renglones":[{"id_articulo":10,"descripcion":"Cuaderno ñandú","cantidad":2,"precio_unitario":100.25}]}]
                """);
        };

        var presupuesto = (await _sut.ObtenerPresupuestosAsync()).Should().ContainSingle().Subject;

        presupuesto.IdCliente.Should().Be(3);
        presupuesto.FechaEmisionUtc.Should().BeCloseTo(new DateTime(2026, 10, 2, 1, 30, 0, DateTimeKind.Utc), TimeSpan.FromSeconds(1));
        presupuesto.FechaEmisionUtc.Kind.Should().Be(DateTimeKind.Utc);
        presupuesto.FechaVencimiento.Should().Be(new DateOnly(2026, 10, 16));
        presupuesto.Total.Should().Be(200.50m);
        presupuesto.Renglones.Should().Equal(new RenglonPresupuestoPendienteDto(10, "Cuaderno ñandú", 2, 100.25m));
        pedido!.Headers.Authorization!.ToString().Should().Be("Bearer claro-cifrado");
        pedido.Headers.GetValues("apikey").Should().Equal("publica");
        pedido.RequestUri!.Query.Should().Contain("estado=eq.Pendiente").And.Contain("renglones.order=orden");
    }

    [Fact]
    public async Task RechazarListaAsync_MotivoLargo_LoRecortaYSoloTocaSiSiguePendiente()
    {
        var id = Guid.NewGuid();

        await _sut.RechazarListaAsync(id, new string('x', 900));

        var (metodo, recurso, cuerpo) = _nube.Pedidos.Should().ContainSingle().Subject;
        metodo.Should().Be(HttpMethod.Patch);
        recurso.Should().Be($"listas_pendientes?id=eq.{id}&estado=eq.Pendiente");
        var cambios = JsonNode.Parse(cuerpo!)!;
        cambios["estado"]!.GetValue<string>().Should().Be("Rechazado");
        cambios["motivo_rechazo"]!.GetValue<string>().Should().HaveLength(500);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, false)]
    [InlineData(HttpStatusCode.BadRequest, true)]
    public async Task ObtenerListasAsync_LaNubeRespondeError_LanzaNubeNoDisponible(HttpStatusCode codigo, bool pedidoRechazado)
    {
        _nube.Interceptar = _ => Responder(codigo, "{}");

        var error = await _sut.Invoking(s => s.ObtenerListasAsync()).Should().ThrowAsync<NubeNoDisponibleException>();

        error.Which.PedidoRechazado.Should().Be(pedidoRechazado);
    }

    [Fact]
    public async Task ObtenerListasAsync_SinInternetORespuestaAjena_LanzaNubeNoDisponible()
    {
        _nube.Interceptar = _ => throw new HttpRequestException("sin red");
        await _sut.Invoking(s => s.ObtenerListasAsync()).Should().ThrowAsync<NubeNoDisponibleException>();

        _nube.Interceptar = _ => Responder(HttpStatusCode.OK, "<html>portal del wifi</html>");
        await _sut.Invoking(s => s.ObtenerListasAsync()).Should().ThrowAsync<NubeNoDisponibleException>();
    }

    private static HttpResponseMessage Responder(HttpStatusCode codigo, string cuerpo)
    {
        return new HttpResponseMessage(codigo) { Content = new StringContent(cuerpo) };
    }
}
