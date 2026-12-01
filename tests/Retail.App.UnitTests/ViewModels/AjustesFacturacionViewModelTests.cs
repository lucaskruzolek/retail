using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.App.Services;
using Retail.App.ViewModels.Ajustes;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.DTOs.Terminales;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

/// <summary>Sección "Facturación electrónica" y "Puntos de venta por terminal" de Ajustes (módulo 5.2, FE-02/04/10/31).</summary>
public class AjustesFacturacionViewModelTests
{
    private const int IdGerente = 7;

    private readonly IConfiguracionComercialService _configuracion = Substitute.For<IConfiguracionComercialService>();
    private readonly ITerminalService _terminales = Substitute.For<ITerminalService>();
    private readonly ICurrentUserSession _session = Substitute.For<ICurrentUserSession>();

    private static DatosFiscalesComercioDto Datos(string? cuit, CondicionFiscalEmisorEnum condicion = CondicionFiscalEmisorEnum.ResponsableInscripto)
    {
        return new DatosFiscalesComercioDto
        {
            CondicionFiscalEmisor = condicion,
            CuitEmisor = cuit,
            TopeConsumidorFinalAnonimo = 417288m,
        };
    }

    private static TerminalDto Terminal(int id, string nombre, int? puntoVenta = null)
    {
        return new TerminalDto { Id = id, Nombre = nombre, NombreEquipo = "PC-" + id, PuntoVenta = puntoVenta };
    }

    private AjustesViewModel CrearViewModel(bool esGerente, DatosFiscalesComercioDto? datos = null, params TerminalDto[] terminales)
    {
        _session.EsGerente.Returns(esGerente);
        _session.IdUsuario.Returns(IdGerente);
        _configuracion.ObtenerDatosFiscalesAsync(Arg.Any<CancellationToken>()).Returns(datos ?? Datos(null));
        _terminales.ListarAsync(Arg.Any<CancellationToken>()).Returns(terminales);
        return new AjustesViewModel(
            Substitute.For<IServicioTema>(),
            Substitute.For<IPreferenciasUsuario>(),
            configuracionComercial: _configuracion,
            session: _session,
            terminales: _terminales);
    }

    // ------------------------------------------------------------------ Datos fiscales

    [Fact]
    public async Task CargarAsync_GerenteConCuit_MuestraLosDatosYLaFacturacionActiva()
    {
        // Arrange
        var viewModel = CrearViewModel(esGerente: true, Datos("30712345678", CondicionFiscalEmisorEnum.Monotributo));

        // Act
        await viewModel.CargarAsync();

        // Assert
        var fiscales = viewModel.DatosFiscales!;
        viewModel.MostrarFacturacion.Should().BeTrue();
        fiscales.CondicionSeleccionada!.Valor.Should().Be(CondicionFiscalEmisorEnum.Monotributo);
        fiscales.Cuit.Should().Be("30-71234567-8");
        fiscales.Tope.Should().Be("417.288,00");
        fiscales.FacturacionActiva.Should().BeTrue();
        fiscales.EstadoFacturacion.Should().Be("Facturación activa");
    }

    [Fact]
    public async Task CargarAsync_GerenteSinCuit_MuestraFacturacionInactiva()
    {
        // Arrange
        var viewModel = CrearViewModel(esGerente: true);

        // Act
        await viewModel.CargarAsync();

        // Assert
        viewModel.DatosFiscales!.FacturacionActiva.Should().BeFalse();
        viewModel.DatosFiscales.EstadoFacturacion.Should().StartWith("Facturación inactiva: cargue el CUIT del comercio");
    }

    [Fact]
    public async Task CargarAsync_NoGerente_OcultaLasSeccionesYNoConsulta()
    {
        // Arrange
        var viewModel = CrearViewModel(esGerente: false);

        // Act
        await viewModel.CargarAsync();

        // Assert
        viewModel.MostrarFacturacion.Should().BeFalse();
        viewModel.MostrarPuntosVenta.Should().BeFalse();
        await _configuracion.DidNotReceive().ObtenerDatosFiscalesAsync(Arg.Any<CancellationToken>());
        await _terminales.DidNotReceive().ListarAsync(Arg.Any<CancellationToken>());
        viewModel.DatosFiscales!.GuardarCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Guardar_DatosValidos_EnviaElDtoConElActorYRelee()
    {
        // Arrange
        var viewModel = CrearViewModel(esGerente: true);
        await viewModel.CargarAsync();
        var fiscales = viewModel.DatosFiscales!;
        fiscales.Cuit = "30-71234567-8";
        fiscales.Tope = "500.000,50";
        _configuracion.ObtenerDatosFiscalesAsync(Arg.Any<CancellationToken>()).Returns(Datos("30712345678"));

        // Act
        await fiscales.GuardarCommand.ExecuteAsync(null);

        // Assert
        await _configuracion.Received(1).CambiarDatosFiscalesAsync(
            IdGerente,
            Arg.Is<CambiarDatosFiscalesDto>(d => d.CuitEmisor == "30-71234567-8"
                && d.TopeConsumidorFinalAnonimo == 500000.50m
                && d.CondicionFiscalEmisor == CondicionFiscalEmisorEnum.ResponsableInscripto),
            Arg.Any<CancellationToken>());
        fiscales.Mensaje.Should().Be("Datos fiscales guardados.");
        fiscales.MensajeEsError.Should().BeFalse();
        fiscales.FacturacionActiva.Should().BeTrue();
    }

    [Fact]
    public async Task CargarAsync_ConPoliticaYDatosDelEmisor_LosMuestra()
    {
        // Arrange
        var datos = Datos("30712345678") with
        {
            PoliticaFacturacion = PoliticaFacturacionEnum.SegunMedioDePago,
            RazonSocialEmisor = "Librería Retail S.R.L.",
            DomicilioComercialEmisor = "Av. Siempreviva 742, Rosario",
            IngresosBrutosEmisor = "901-123456-7",
            InicioActividadesEmisor = new DateOnly(2015, 3, 1),
        };
        var viewModel = CrearViewModel(esGerente: true, datos);

        // Act
        await viewModel.CargarAsync();

        // Assert
        var fiscales = viewModel.DatosFiscales!;
        fiscales.PoliticaSeleccionada!.Valor.Should().Be(PoliticaFacturacionEnum.SegunMedioDePago);
        fiscales.RazonSocialEmisor.Should().Be("Librería Retail S.R.L.");
        fiscales.DomicilioComercialEmisor.Should().Be("Av. Siempreviva 742, Rosario");
        fiscales.IngresosBrutosEmisor.Should().Be("901-123456-7");
        fiscales.InicioActividadesEmisor.Should().Be("01/03/2015");
    }

    [Fact]
    public async Task CargarAsync_SinDatosDelEmisor_DejaLosCamposVaciosYLaPoliticaDeFabrica()
    {
        // Arrange
        var viewModel = CrearViewModel(esGerente: true);

        // Act
        await viewModel.CargarAsync();

        // Assert
        var fiscales = viewModel.DatosFiscales!;
        fiscales.PoliticaSeleccionada!.Valor.Should().Be(PoliticaFacturacionEnum.SiempreFacturar);
        fiscales.RazonSocialEmisor.Should().BeEmpty();
        fiscales.InicioActividadesEmisor.Should().BeEmpty();
    }

    [Fact]
    public async Task Guardar_ConPoliticaYDatosDelEmisor_LosEnviaEnElDto()
    {
        // Arrange
        var viewModel = CrearViewModel(esGerente: true);
        await viewModel.CargarAsync();
        var fiscales = viewModel.DatosFiscales!;
        fiscales.Cuit = "30-71234567-8";
        fiscales.Tope = "500.000,50";
        fiscales.PoliticaSeleccionada = fiscales.OpcionesPolitica.Single(o => o.Valor == PoliticaFacturacionEnum.SegunMedioDePago);
        fiscales.RazonSocialEmisor = "  Librería Retail S.R.L.  ";
        fiscales.DomicilioComercialEmisor = "Av. Siempreviva 742, Rosario";
        fiscales.IngresosBrutosEmisor = "901-123456-7";
        fiscales.InicioActividadesEmisor = "1/3/2015";

        // Act
        await fiscales.GuardarCommand.ExecuteAsync(null);

        // Assert
        await _configuracion.Received(1).CambiarDatosFiscalesAsync(
            IdGerente,
            Arg.Is<CambiarDatosFiscalesDto>(d => d.PoliticaFacturacion == PoliticaFacturacionEnum.SegunMedioDePago
                && d.RazonSocialEmisor == "Librería Retail S.R.L."
                && d.DomicilioComercialEmisor == "Av. Siempreviva 742, Rosario"
                && d.IngresosBrutosEmisor == "901-123456-7"
                && d.InicioActividadesEmisor == new DateOnly(2015, 3, 1)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Guardar_ConLosCuatroDatosDelEmisorVacios_NoLosEnviaYNoLosToca()
    {
        // Arrange
        var viewModel = CrearViewModel(esGerente: true);
        await viewModel.CargarAsync();
        var fiscales = viewModel.DatosFiscales!;
        fiscales.Cuit = "30-71234567-8";
        fiscales.Tope = "500.000,50";
        fiscales.RazonSocialEmisor = "   ";

        // Act
        await fiscales.GuardarCommand.ExecuteAsync(null);

        // Assert
        await _configuracion.Received(1).CambiarDatosFiscalesAsync(
            IdGerente,
            Arg.Is<CambiarDatosFiscalesDto>(d => !d.InformaDatosEmisor && d.RazonSocialEmisor == null && d.InicioActividadesEmisor == null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Guardar_InicioDeActividadesQueNoEsUnaFecha_NoLlamaAlServicioYAvisa()
    {
        // Arrange
        var viewModel = CrearViewModel(esGerente: true);
        await viewModel.CargarAsync();
        viewModel.DatosFiscales!.InicioActividadesEmisor = "marzo de 2015";

        // Act
        await viewModel.DatosFiscales.GuardarCommand.ExecuteAsync(null);

        // Assert
        await _configuracion.DidNotReceive().CambiarDatosFiscalesAsync(Arg.Any<int>(), Arg.Any<CambiarDatosFiscalesDto>(), Arg.Any<CancellationToken>());
        viewModel.DatosFiscales.MensajeEsError.Should().BeTrue();
        viewModel.DatosFiscales.Mensaje.Should().Contain("inicio de actividades");
    }

    [Fact]
    public async Task Guardar_ElValidadorRechazaLosDatosDelEmisor_MuestraLosErrores()
    {
        // Arrange
        var viewModel = CrearViewModel(esGerente: true);
        await viewModel.CargarAsync();
        viewModel.DatosFiscales!.RazonSocialEmisor = "Librería Retail S.R.L.";
        _configuracion
            .CambiarDatosFiscalesAsync(Arg.Any<int>(), Arg.Any<CambiarDatosFiscalesDto>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ValidationException([new ValidationFailure("DomicilioComercialEmisor", "Complete los cuatro datos del emisor.")]));

        // Act
        await viewModel.DatosFiscales.GuardarCommand.ExecuteAsync(null);

        // Assert
        viewModel.DatosFiscales.Mensaje.Should().Be("Complete los cuatro datos del emisor.");
        viewModel.DatosFiscales.MensajeEsError.Should().BeTrue();
    }

    [Fact]
    public async Task Guardar_ConElCuitCargado_AvisaALaSeccionDeTerminalesQueLaFacturacionEstaActiva()
    {
        // Arrange
        var viewModel = CrearViewModel(esGerente: true, datos: null, Terminal(1, "Caja 1"));
        await viewModel.CargarAsync();
        viewModel.PuntosVenta!.Terminales[0].MostrarAviso.Should().BeFalse("sin CUIT no se factura");
        viewModel.DatosFiscales!.Cuit = "30-71234567-8";
        _configuracion.ObtenerDatosFiscalesAsync(Arg.Any<CancellationToken>()).Returns(Datos("30712345678"));

        // Act
        await viewModel.DatosFiscales.GuardarCommand.ExecuteAsync(null);

        // Assert
        viewModel.PuntosVenta.HayTerminalesSinPuntoVenta.Should().BeTrue();
        viewModel.PuntosVenta.Terminales[0].MostrarAviso.Should().BeTrue();
    }

    [Fact]
    public async Task Guardar_ElDominioRechazaPorFe04_MuestraElMensajeDelDominio()
    {
        // Arrange
        const string mensaje = "No se puede cambiar el CUIT: hay comprobantes pendientes. Resuélvalos en la Consola Fiscal.";
        var viewModel = CrearViewModel(esGerente: true, Datos("30712345678"));
        await viewModel.CargarAsync();
        _configuracion
            .CambiarDatosFiscalesAsync(Arg.Any<int>(), Arg.Any<CambiarDatosFiscalesDto>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new DomainException(mensaje));

        // Act
        await viewModel.DatosFiscales!.GuardarCommand.ExecuteAsync(null);

        // Assert
        viewModel.DatosFiscales.Mensaje.Should().Be(mensaje);
        viewModel.DatosFiscales.MensajeEsError.Should().BeTrue();
        viewModel.DatosFiscales.EstaGuardando.Should().BeFalse();
    }

    [Fact]
    public async Task Guardar_ElValidadorRechazaElCuit_MuestraLosErroresDeValidacion()
    {
        // Arrange
        var viewModel = CrearViewModel(esGerente: true);
        await viewModel.CargarAsync();
        _configuracion
            .CambiarDatosFiscalesAsync(Arg.Any<int>(), Arg.Any<CambiarDatosFiscalesDto>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ValidationException([new ValidationFailure("CuitEmisor", "Revise el CUIT.")]));

        // Act
        await viewModel.DatosFiscales!.GuardarCommand.ExecuteAsync(null);

        // Assert
        viewModel.DatosFiscales.Mensaje.Should().Be("Revise el CUIT.");
        viewModel.DatosFiscales.MensajeEsError.Should().BeTrue();
    }

    [Fact]
    public async Task Guardar_TopeNoNumerico_NoLlamaAlServicioYAvisa()
    {
        // Arrange
        var viewModel = CrearViewModel(esGerente: true);
        await viewModel.CargarAsync();
        viewModel.DatosFiscales!.Tope = "abc";

        // Act
        await viewModel.DatosFiscales.GuardarCommand.ExecuteAsync(null);

        // Assert
        viewModel.DatosFiscales.MensajeEsError.Should().BeTrue();
        await _configuracion.DidNotReceive().CambiarDatosFiscalesAsync(
            Arg.Any<int>(), Arg.Any<CambiarDatosFiscalesDto>(), Arg.Any<CancellationToken>());
    }

    // ------------------------------------------------------------------ Puntos de venta por terminal

    [Fact]
    public async Task CargarAsync_Gerente_ListaLasTerminalesConSuPuntoDeVenta()
    {
        // Arrange
        var viewModel = CrearViewModel(esGerente: true, Datos("30712345678"), Terminal(1, "Caja 1", 3), Terminal(2, "Caja 2"));

        // Act
        await viewModel.CargarAsync();

        // Assert
        var filas = viewModel.PuntosVenta!.Terminales;
        filas.Should().HaveCount(2);
        filas[0].PuntoVentaTexto.Should().Be("3");
        filas[1].PuntoVentaTexto.Should().BeEmpty();
    }

    [Fact]
    public async Task CargarAsync_FacturacionActivaYTerminalSinPuntoVenta_AvisaQueNoPodraCobrar()
    {
        // Arrange
        var viewModel = CrearViewModel(esGerente: true, Datos("30712345678"), Terminal(1, "Caja 1", 3), Terminal(2, "Caja 2"));

        // Act
        await viewModel.CargarAsync();

        // Assert
        viewModel.PuntosVenta!.HayTerminalesSinPuntoVenta.Should().BeTrue();
        viewModel.PuntosVenta.Terminales[0].MostrarAviso.Should().BeFalse();
        viewModel.PuntosVenta.Terminales[1].MostrarAviso.Should().BeTrue();
    }

    [Fact]
    public async Task CargarAsync_FacturacionInactiva_NoAvisaDeTerminalesSinPuntoVenta()
    {
        // Arrange
        var viewModel = CrearViewModel(esGerente: true, datos: null, Terminal(1, "Caja 1"));

        // Act
        await viewModel.CargarAsync();

        // Assert
        viewModel.PuntosVenta!.HayTerminalesSinPuntoVenta.Should().BeFalse();
        viewModel.PuntosVenta.Terminales[0].MostrarAviso.Should().BeFalse();
    }

    [Fact]
    public async Task Asignar_PuntoDeVentaValido_LoGuardaConElActorYQuitaElAviso()
    {
        // Arrange
        var viewModel = CrearViewModel(esGerente: true, Datos("30712345678"), Terminal(2, "Caja 2"));
        await viewModel.CargarAsync();
        var fila = viewModel.PuntosVenta!.Terminales[0];
        _terminales.AsignarPuntoVentaAsync(IdGerente, 2, 5, Arg.Any<CancellationToken>()).Returns(Terminal(2, "Caja 2", 5));
        fila.PuntoVentaTexto = "5";

        // Act
        await fila.AsignarCommand.ExecuteAsync(null);

        // Assert
        await _terminales.Received(1).AsignarPuntoVentaAsync(IdGerente, 2, 5, Arg.Any<CancellationToken>());
        fila.PuntoVentaGuardado.Should().Be(5);
        fila.Mensaje.Should().Be("Punto de venta asignado.");
        fila.MensajeEsError.Should().BeFalse();
        fila.MostrarAviso.Should().BeFalse();
        viewModel.PuntosVenta.HayTerminalesSinPuntoVenta.Should().BeFalse();
    }

    [Fact]
    public async Task Asignar_ElDominioRechazaPorDuplicado_MuestraElMensajeEnLaFila()
    {
        // Arrange
        const string mensaje = "El punto de venta 5 ya lo usa la terminal Caja 1.";
        var viewModel = CrearViewModel(esGerente: true, Datos("30712345678"), Terminal(2, "Caja 2"));
        await viewModel.CargarAsync();
        var fila = viewModel.PuntosVenta!.Terminales[0];
        _terminales.AsignarPuntoVentaAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new DomainException(mensaje));
        fila.PuntoVentaTexto = "5";

        // Act
        await fila.AsignarCommand.ExecuteAsync(null);

        // Assert
        fila.Mensaje.Should().Be(mensaje);
        fila.MensajeEsError.Should().BeTrue();
        fila.PuntoVentaGuardado.Should().BeNull();
        fila.MostrarAviso.Should().BeTrue();
    }

    [Fact]
    public async Task Asignar_FueraDeRango_NoLlamaAlServicioYAvisaElRango()
    {
        // Arrange
        var viewModel = CrearViewModel(esGerente: true, Datos("30712345678"), Terminal(2, "Caja 2"));
        await viewModel.CargarAsync();
        var fila = viewModel.PuntosVenta!.Terminales[0];
        fila.PuntoVentaTexto = "100000";

        // Act
        await fila.AsignarCommand.ExecuteAsync(null);

        // Assert
        fila.Mensaje.Should().Contain("entre 1 y 99999");
        fila.MensajeEsError.Should().BeTrue();
        await _terminales.DidNotReceive().AsignarPuntoVentaAsync(
            Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Asignar_SinCambiosOTextoVacio_NoSePuedeEjecutar()
    {
        // Arrange
        var viewModel = CrearViewModel(esGerente: true, Datos("30712345678"), Terminal(1, "Caja 1", 3), Terminal(2, "Caja 2"));
        await viewModel.CargarAsync();

        // Act
        var filas = viewModel.PuntosVenta!.Terminales;

        // Assert
        filas[0].AsignarCommand.CanExecute(null).Should().BeFalse("el valor es el mismo que el guardado");
        filas[1].AsignarCommand.CanExecute(null).Should().BeFalse("no hay un número escrito");
    }
}
