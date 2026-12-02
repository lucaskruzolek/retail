using FluentAssertions;
using Retail.Application.DTOs.Pedidos;
using Retail.Application.Services;
using Retail.Domain.Enums;
using Xunit;

namespace Retail.Application.UnitTests.Services;

public class TextoEnvioPedidoTests
{
    private static PedidoParaEnvioDto CrearPedido(params RenglonPedidoParaEnvioDto[] renglones)
    {
        return new PedidoParaEnvioDto
        {
            IdPedido = 15,
            RazonSocialProveedor = "Distribuidora Sur",
            Estado = EstadoPedidoEnum.Emitido,
            Renglones = renglones
        };
    }

    private static RenglonPedidoParaEnvioDto Renglon(string codigo, string descripcion, int cantidad)
    {
        return new RenglonPedidoParaEnvioDto { CodigoProveedor = codigo, Descripcion = descripcion, Cantidad = cantidad };
    }

    [Fact]
    public void Componer_PedidoConDosRenglones_DevuelveSoloLosRenglones()
    {
        var pedido = CrearPedido(
            Renglon("AB-123", "Cuaderno Rivadavia 48 h", 10),
            Renglon("CL-880", "Lápiz negro HB", 5));

        var texto = TextoEnvioPedido.Componer(pedido);

        texto.Should().Be(
            "• [AB-123] Cuaderno Rivadavia 48 h × 10\n" +
            "• [CL-880] Lápiz negro HB × 5");
    }

    [Fact]
    public void Componer_CualquierPedido_NoLlevaEncabezadoProveedorNiTotales()
    {
        var texto = TextoEnvioPedido.Componer(CrearPedido(Renglon("A-1", "Goma", 3)));

        texto.Should().NotContain("Pedido")
            .And.NotContain("Distribuidora Sur")
            .And.NotContain("Fecha")
            .And.NotContain("artículo")
            .And.NotContain("unidad");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Componer_CodigoVacioOEnBlanco_OmiteLosCorchetes(string codigo)
    {
        var texto = TextoEnvioPedido.Componer(CrearPedido(Renglon(codigo, "Lápiz negro HB", 5)));

        texto.Should().Be("• Lápiz negro HB × 5");
    }

    [Fact]
    public void Componer_SinRenglones_DevuelveTextoVacio()
    {
        TextoEnvioPedido.Componer(CrearPedido()).Should().BeEmpty();
    }

    [Fact]
    public void Componer_VariosRenglones_NoTerminaConSaltoDeLineaNiLlevaPrecios()
    {
        var texto = TextoEnvioPedido.Componer(CrearPedido(Renglon("A-1", "Goma", 3), Renglon("A-2", "Regla", 1)));

        texto.Should().NotEndWith("\n").And.NotContain("$");
    }

    [Fact]
    public void Componer_PedidoNulo_LanzaArgumentNullException()
    {
        var act = () => TextoEnvioPedido.Componer(null!);

        act.Should().Throw<ArgumentNullException>();
    }
}
