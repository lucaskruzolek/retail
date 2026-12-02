using FluentAssertions;
using Retail.Application.DTOs.Pedidos;
using Retail.Domain.Enums;
using Retail.Infrastructure.Pedidos;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Pedidos;

/// <summary>
/// Imagen del pedido para el proveedor (EP-07, EP-09). No necesita base de datos: genera PNG reales con QuestPDF.
/// </summary>
public class GeneradorImagenPedidoTests
{
    private static readonly byte[] FirmaPng = [0x89, 0x50, 0x4E, 0x47];

    private static GeneradorImagenPedido CrearGenerador()
    {
        return new GeneradorImagenPedido();
    }

    private static PedidoParaEnvioDto CrearPedido(int cantidadRenglones)
    {
        return new PedidoParaEnvioDto
        {
            IdPedido = 15,
            RazonSocialProveedor = "Distribuidora Sur",
            Estado = EstadoPedidoEnum.Borrador,
            Renglones = Enumerable.Range(1, cantidadRenglones)
                .Select(i => new RenglonPedidoParaEnvioDto
                {
                    CodigoProveedor = $"AB-{i:D3}",
                    Descripcion = $"Cuaderno Rivadavia 48 h tapa dura n.º {i}",
                    Cantidad = i
                })
                .ToList()
        };
    }

    [Fact]
    public async Task GenerarAsync_PedidoChico_DevuelveUnaPngValida()
    {
        var imagenes = await CrearGenerador().GenerarAsync(CrearPedido(3));

        imagenes.Should().ContainSingle();
        imagenes[0].Take(4).Should().Equal(FirmaPng);
    }

    [Fact]
    public async Task GenerarAsync_PedidoChico_ProduceImagenDe1080PxDeAncho()
    {
        var imagenes = await CrearGenerador().GenerarAsync(CrearPedido(3));

        // El ancho de una PNG son los 4 bytes big-endian que siguen a la firma (8) y al encabezado del chunk IHDR (8).
        var ancho = (imagenes[0][16] << 24) | (imagenes[0][17] << 16) | (imagenes[0][18] << 8) | imagenes[0][19];
        ancho.Should().Be(1080);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(35, 1)]
    [InlineData(36, 2)]
    [InlineData(70, 2)]
    [InlineData(71, 3)]
    public async Task GenerarAsync_SegunCantidadDeRenglones_PartePorTramosDe35(int renglones, int imagenesEsperadas)
    {
        var imagenes = await CrearGenerador().GenerarAsync(CrearPedido(renglones));

        imagenes.Should().HaveCount(imagenesEsperadas);
        imagenes.Should().OnlyContain(i => i.Length > FirmaPng.Length && i.Take(4).SequenceEqual(FirmaPng));
    }

    [Fact]
    public void DividirEnTramos_ConMasDe35Renglones_NoPierdeNiRepiteRenglones()
    {
        var pedido = CrearPedido(80);

        var tramos = GeneradorImagenPedido.DividirEnTramos(pedido.Renglones);

        tramos.Select(t => t.Count).Should().Equal(35, 35, 10);
        tramos.SelectMany(t => t).Should().Equal(pedido.Renglones);
    }

    [Fact]
    public async Task GenerarAsync_PedidoNulo_LanzaArgumentNullException()
    {
        var act = () => CrearGenerador().GenerarAsync(null!);

        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task GenerarAsync_TokenCancelado_LanzaOperationCanceledException()
    {
        using var cancelacion = new CancellationTokenSource();
        await cancelacion.CancelAsync();

        var act = () => CrearGenerador().GenerarAsync(CrearPedido(3), cancelacion.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
