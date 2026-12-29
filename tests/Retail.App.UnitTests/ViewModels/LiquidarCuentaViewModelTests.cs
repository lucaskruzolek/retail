using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.App.Services;
using Retail.App.UnitTests.Snapshots;
using Retail.App.ViewModels.Clientes;
using Retail.Application.DTOs.Caja;
using Retail.Application.DTOs.Clientes;
using Retail.Application.DTOs.Liquidaciones;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

/// <summary>
/// Datos: tres ventas por 43.500 (45.900 a precio de hoy), la última solo se cobra; ya se pagaron 2.000 a cuenta.
/// </summary>
public class LiquidarCuentaViewModelTests
{
    private readonly ILiquidacionService _liquidaciones = Substitute.For<ILiquidacionService>();
    private readonly IFiscalService _fiscal = Substitute.For<IFiscalService>();
    private readonly ICajaService _caja = Substitute.For<ICajaService>();
    private readonly ICurrentUserSession _sesion = Substitute.For<ICurrentUserSession>();
    private readonly LiquidarCuentaViewModel _sut;

    public LiquidarCuentaViewModelTests()
    {
        _liquidaciones.ObtenerPendientesAsync(10, Arg.Any<CancellationToken>()).Returns(DatosDeMuestra.CuentaPendiente());
        _liquidaciones.ListarAsync(10, Arg.Any<CancellationToken>()).Returns(DatosDeMuestra.LiquidacionesAnteriores());
        _sesion.IdUsuario.Returns(2);
        _caja.ObtenerTurnoActivoAsync(Arg.Any<CancellationToken>()).Returns(new TurnoCajaDto
        {
            IdTurno = 4,
            IdUsuario = 2,
            FechaApertura = DateTime.UtcNow,
            SaldoInicial = 0m,
            Estado = EstadoTurnoEnum.Abierto
        });

        _sut = new LiquidarCuentaViewModel(
            _liquidaciones, _fiscal, _caja, Substitute.For<IExportadorFacturaPdf>(), Substitute.For<IVentaDialogService>(), _sesion,
            NullLogger<LiquidarCuentaViewModel>.Instance,
            new ClienteDto
            {
                IdCliente = 10,
                RazonSocialONombre = "Escuela N.º 12",
                TipoDocumento = TipoDocumentoEnum.Cuit,
                NumeroDocumento = "30711223344",
                CondicionIva = CondicionIvaEnum.Exento,
                TieneCuentaCorriente = true,
                LimiteCredito = 150000m,
                SaldoCuentaCorriente = 41500m
            });
    }

    [Fact]
    public async Task InicializarAsync_NoSugierePrecioYNoPermiteConfirmar()
    {
        await _sut.InicializarAsync();

        _sut.TodasElegidas.Should().BeTrue();
        _sut.HayQueElegirPrecio.Should().BeTrue();
        _sut.EsOriginal.Should().BeFalse();
        _sut.EsActualizado.Should().BeFalse();
        _sut.ACobrar.Should().BeNull();
        _sut.TotalOriginalTexto.Should().EndWith("43.500,00");
        _sut.TotalActualizadoTexto.Should().EndWith("45.900,00");
        _sut.ConfirmarCommand.CanExecute(null).Should().BeFalse();
    }

    [Theory]
    [InlineData(false, 41500)]
    [InlineData(true, 43900)]
    public async Task ElegirPrecio_DescuentaLoPagadoACuentaYPermiteConfirmar(bool actualizar, decimal aCobrar)
    {
        await _sut.InicializarAsync();

        _sut.EsActualizado = actualizar;
        _sut.EsOriginal = !actualizar;

        _sut.ACobrar.Should().Be(aCobrar);
        _sut.EfectivoRecibido.Should().Be(aCobrar);
        _sut.TextoConfirmar.Should().Be("Cobrar y facturar");
        _sut.ConfirmarCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task ElegirSoloVentasYaFacturadas_NoPreguntaElPrecioNiOfreceFacturar()
    {
        // Arrange
        await _sut.InicializarAsync();

        // Act
        _sut.TodasElegidas = false;
        _sut.Ventas[2].Elegida = true;

        // Assert
        _sut.TodasElegidas.Should().BeNull();
        _sut.HayQueElegirPrecio.Should().BeFalse();
        _sut.PuedeFacturar.Should().BeFalse();
        _sut.ACobrar.Should().Be(2000m);
        _sut.TextoConfirmar.Should().Be("Cobrar");
        _sut.ConfirmarCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task Confirmar_EnviaLoQueVioElOperadorYCierra()
    {
        // Arrange
        await _sut.InicializarAsync();
        _sut.Ventas[2].Elegida = false;
        _sut.EsActualizado = true;
        bool? cerrado = null;
        _sut.RequestClose += (_, resultado) => cerrado = resultado;

        // Act
        await _sut.ConfirmarCommand.ExecuteAsync(null);

        // Assert
        cerrado.Should().BeTrue();
        await _liquidaciones.Received(1).LiquidarAsync(
            Arg.Is<LiquidarCuentaDto>(d => d.IdTurno == 4
                && d.IdUsuario == 2
                && d.IdsVentas.Count == 2
                && !d.IdsVentas.Contains(1090)
                && d.ModoPrecio == ModoPrecioLiquidacionEnum.Actualizado
                && d.TotalVisto == 41900m
                && d.ACobrarVisto == 39900m
                && d.Facturar),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Confirmar_ElServicioRechaza_MuestraElMotivoYSigueAbierto()
    {
        // Arrange
        await _sut.InicializarAsync();
        _sut.EsOriginal = true;
        _liquidaciones.LiquidarAsync(Arg.Any<LiquidarCuentaDto>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new DomainException("Los importes cambiaron."));
        bool cerrado = false;
        _sut.RequestClose += (_, _) => cerrado = true;

        // Act
        await _sut.ConfirmarCommand.ExecuteAsync(null);

        // Assert
        _sut.MensajeError.Should().Be("Los importes cambiaron.");
        _sut.EstaProcesando.Should().BeFalse();
        cerrado.Should().BeFalse();
    }

    [Fact]
    public async Task Confirmar_EfectivoInsuficiente_NoCobra()
    {
        await _sut.InicializarAsync();
        _sut.EsOriginal = true;
        _sut.EfectivoRecibido = 100m;

        await _sut.ConfirmarCommand.ExecuteAsync(null);

        _sut.TieneError.Should().BeTrue();
        await _liquidaciones.DidNotReceiveWithAnyArgs().LiquidarAsync(default!, default);
    }

    [Fact]
    public async Task Confirmar_SinTurnoAbierto_NoCobra()
    {
        await _sut.InicializarAsync();
        _sut.EsOriginal = true;
        _caja.ObtenerTurnoActivoAsync(Arg.Any<CancellationToken>()).Returns((TurnoCajaDto?)null);

        await _sut.ConfirmarCommand.ExecuteAsync(null);

        _sut.MensajeError.Should().Contain("turno de caja");
        await _liquidaciones.DidNotReceiveWithAnyArgs().LiquidarAsync(default!, default);
    }

    [Fact]
    public async Task VerAnteriores_CadaFilaOfreceLoQueAdmiteSuFactura()
    {
        // Arrange
        await _sut.InicializarAsync();

        // Act
        _sut.VerAnteriores = true;
        await EsperarAsync(() => _sut.Anteriores.Count == 3);

        // Assert
        _sut.Anteriores.Select(a => a.PuedeFacturar).Should().Equal(true, false, false);
        _sut.Anteriores.Select(a => a.PuedeDescargar).Should().Equal(false, false, true);
        _sut.Anteriores.Select(a => a.FacturaTexto).Should().Equal("Sin factura", "Pendiente", "00003-00000214");
    }

    private static async Task EsperarAsync(Func<bool> condicion)
    {
        for (int i = 0; i < 200 && !condicion(); i++)
        {
            await Task.Delay(10);
        }
    }
}
