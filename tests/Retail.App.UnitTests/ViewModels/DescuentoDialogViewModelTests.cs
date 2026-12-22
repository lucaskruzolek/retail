using FluentAssertions;
using Retail.App.ViewModels.Comun;
using Retail.Application.DTOs.Common;
using Retail.Domain.Enums;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

public class DescuentoDialogViewModelTests
{
    private static DescuentoDialogViewModel Crear(decimal importe = 1235m, DescuentoDto? actual = null)
    {
        return new DescuentoDialogViewModel("Descuento", importe, actual);
    }

    [Fact]
    public void Nuevo_SinDescuento_ArrancaEnPorcentajeSinPoderAplicarNiQuitar()
    {
        var sut = Crear();

        sut.EsPorcentaje.Should().BeTrue();
        sut.TieneDescuentoActual.Should().BeFalse();
        sut.TieneError.Should().BeFalse();
        sut.AplicarCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public void Nuevo_ConDescuentoActual_LoPrecargaYPermiteQuitarlo()
    {
        var sut = Crear(actual: new DescuentoDto(TipoDescuentoEnum.Monto, 200m));

        sut.EsMonto.Should().BeTrue();
        sut.TextoValor.Should().Be("200");
        sut.TieneDescuentoActual.Should().BeTrue();

        sut.QuitarCommand.Execute(null);

        sut.Resultado.Should().NotBeNull();
        sut.Resultado!.Descuento.Should().BeNull();
    }

    [Theory]
    [InlineData(true, "0")]
    [InlineData(true, "101")]
    [InlineData(true, "1,005")]
    [InlineData(true, "-5")]
    [InlineData(false, "1236")]
    [InlineData(false, "abc")]
    public void TextoValor_Invalido_MuestraErrorYNoDejaAplicar(bool porcentaje, string texto)
    {
        var sut = Crear();
        sut.EsPorcentaje = porcentaje;

        sut.TextoValor = texto;

        sut.TieneError.Should().BeTrue();
        sut.AplicarCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public void Aplicar_PorcentajeValido_DevuelveElDescuentoYMuestraLaVistaPrevia()
    {
        var sut = Crear();
        var cerrado = false;
        sut.CierreSolicitado += (_, _) => cerrado = true;

        sut.TextoValor = "10";

        sut.DescuentoTexto.Should().Contain("124");
        sut.ResultadoTexto.Should().Contain("1.111");

        sut.AplicarCommand.Execute(null);

        sut.Resultado!.Descuento.Should().Be(new DescuentoDto(TipoDescuentoEnum.Porcentaje, 10m));
        cerrado.Should().BeTrue();
    }
}
