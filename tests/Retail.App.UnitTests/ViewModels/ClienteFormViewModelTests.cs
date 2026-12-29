using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using NSubstitute;
using Retail.App.ViewModels.Clientes;
using Retail.Application.DTOs.Clientes;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

public class ClienteFormViewModelTests
{
    private readonly ClienteFormViewModel _sut = new();

    [Fact]
    public void ConfigurarAlta_InicializaEstadoPredeterminado()
    {
        // Act
        _sut.ConfigurarAlta();

        // Assert
        _sut.EsModoEdicion.Should().BeFalse();
        _sut.EsAlta.Should().BeTrue();
        _sut.IdCliente.Should().Be(0);
        _sut.RazonSocialONombre.Should().BeEmpty();
        _sut.TieneCuentaCorriente.Should().BeFalse();
        _sut.LimiteCredito.Should().Be(0m);
        _sut.TieneError.Should().BeFalse();
        _sut.TituloVentana.Should().Be("Nuevo Cliente");
    }

    [Fact]
    public void ConfigurarEdicion_ClienteSinDocumento_AbreConTipoPorDefectoYNumeroVacio()
    {
        // Arrange
        var cliente = new ClienteDto
        {
            IdCliente = 7,
            RazonSocialONombre = "Ana Pérez",
            TipoDocumento = null,
            NumeroDocumento = null,
            CondicionIva = CondicionIvaEnum.ConsumidorFinal,
            TieneCuentaCorriente = false,
            LimiteCredito = 0m,
            SaldoCuentaCorriente = 0m
        };

        // Act
        _sut.ConfigurarEdicion(cliente);

        // Assert
        _sut.TipoDocumento.Should().Be(TipoDocumentoEnum.Dni);
        _sut.NumeroDocumento.Should().BeEmpty();
    }

    [Fact]
    public void ConfigurarEdicion_CargaDatosDelClienteCorrectamente()
    {
        // Arrange
        var cliente = new ClienteDto
        {
            IdCliente = 42,
            RazonSocialONombre = "Librería Central S.A.",
            TipoDocumento = TipoDocumentoEnum.Cuit,
            NumeroDocumento = "33-55667788-9",
            CondicionIva = CondicionIvaEnum.ResponsableInscripto,
            DomicilioFiscal = "Calle Falsa 123",
            Telefono = "11-2233-4455",
            Email = "contacto@central.com",
            TieneCuentaCorriente = true,
            LimiteCredito = 75000m,
            SaldoCuentaCorriente = 15000m
        };

        // Act
        _sut.ConfigurarEdicion(cliente);

        // Assert
        _sut.EsModoEdicion.Should().BeTrue();
        _sut.EsAlta.Should().BeFalse();
        _sut.IdCliente.Should().Be(42);
        _sut.RazonSocialONombre.Should().Be("Librería Central S.A.");
        _sut.TipoDocumento.Should().Be(TipoDocumentoEnum.Cuit);
        _sut.NumeroDocumento.Should().Be("33-55667788-9");
        _sut.CondicionIva.Should().Be(CondicionIvaEnum.ResponsableInscripto);
        _sut.TieneCuentaCorriente.Should().BeTrue();
        _sut.LimiteCredito.Should().Be(75000m);
        _sut.TituloVentana.Should().Be("Modificar Cliente");
    }

    [Fact]
    public void TieneCuentaCorriente_AlDesmarcar_ReseteaLimiteCreditoACero()
    {
        // Arrange
        _sut.TieneCuentaCorriente = true;
        _sut.LimiteCredito = 50000m;

        // Act
        _sut.TieneCuentaCorriente = false;

        // Assert
        _sut.LimiteCredito.Should().Be(0m);
    }

    [Fact]
    public void TieneCuentaCorriente_AlMarcar_AsignaLimiteSugerido()
    {
        // Arrange
        _sut.TieneCuentaCorriente = false;
        _sut.LimiteCredito = 0m;

        // Act
        _sut.TieneCuentaCorriente = true;

        // Assert
        _sut.LimiteCredito.Should().Be(10000m);
    }

    [Fact]
    public void LimiteCreditoTexto_ImporteGrande_SeLeeSinReformatearLoEscrito()
    {
        _sut.TieneCuentaCorriente = true;

        _sut.LimiteCreditoTexto = "2500000,";

        _sut.LimiteCredito.Should().Be(2500000m);
        _sut.LimiteCreditoTexto.Should().Be("2500000,");
    }

    [Fact]
    public void GenerarCrearDto_SinLimite_EnviaLaMarcaYLimiteCero()
    {
        _sut.TieneCuentaCorriente = true;
        _sut.SinLimiteCredito = true;

        var dto = _sut.GenerarCrearDto();

        dto.SinLimiteCredito.Should().BeTrue();
        dto.LimiteCredito.Should().Be(0m);
        _sut.PuedeEditarLimite.Should().BeFalse();
    }

    // Las reglas de formato (nombre según tipo de documento, DNI/CUIT, email, teléfono) se prueban en
    // ClienteValidatorTests: el ViewModel ya no las replica.

    [Fact]
    public void InformarError_ValidationException_ListaCadaErrorEnUnaLinea()
    {
        // Arrange
        var ex = new ValidationException(
        [
            new ValidationFailure("RazonSocialONombre", "Revise el nombre del cliente."),
            new ValidationFailure("NumeroDocumento", "Revise el número de documento.")
        ]);

        // Act
        _sut.InformarError(ex);

        // Assert
        _sut.MensajeError.Should().Be("Revise el nombre del cliente.\nRevise el número de documento.");
        _sut.TieneError.Should().BeTrue();
    }

    [Fact]
    public void InformarError_OtraExcepcion_MuestraSuMensaje()
    {
        // Act
        _sut.InformarError(new InvalidOperationException("Ya existe un cliente activo registrado con el número de documento '12345678'."));

        // Assert
        _sut.MensajeError.Should().Contain("12345678");
    }

    [Fact]
    public void GenerarCrearDto_ProduceDtoConValoresSanitizados()
    {
        // Arrange
        _sut.RazonSocialONombre = "  Papelería Belgrano  ";
        _sut.TipoDocumento = TipoDocumentoEnum.Cuit;
        _sut.NumeroDocumento = " 30-11223344-5 ";
        _sut.CondicionIva = CondicionIvaEnum.ResponsableInscripto;
        _sut.DomicilioFiscal = "  Av. Belgrano 1000  ";
        _sut.Telefono = " 11-44556677 ";
        _sut.Email = " info@belgrano.com ";
        _sut.TieneCuentaCorriente = true;
        _sut.LimiteCredito = 40000m;

        // Act
        var dto = _sut.GenerarCrearDto();

        // Assert
        dto.RazonSocialONombre.Should().Be("Papelería Belgrano");
        dto.NumeroDocumento.Should().Be("30-11223344-5"); // la interfaz solo recorta: normaliza el agregado
        dto.DomicilioFiscal.Should().Be("Av. Belgrano 1000");
        dto.Telefono.Should().Be("11-44556677");
        dto.Email.Should().Be("info@belgrano.com");
        dto.TieneCuentaCorriente.Should().BeTrue();
        dto.LimiteCredito.Should().Be(40000m);
    }

    // ---------- Consulta del padrón de ARCA (RF-34) ----------

    private const string CuitValido = "30712345671";

    private static async Task<(ClienteFormViewModel Vm, IPadronService Padron)> CrearConPadronAsync(
        ResultadoConsultaPadronDto? resultado = null,
        bool disponible = true)
    {
        var padron = Substitute.For<IPadronService>();
        padron.EstaDisponibleAsync(Arg.Any<CancellationToken>()).Returns(disponible);
        padron.ConsultarAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(resultado ?? new ResultadoConsultaPadronDto { Estado = EstadoConsultaPadronEnum.NoDisponible });

        var vm = new ClienteFormViewModel(padron);
        await vm.InicializarConsultaArcaAsync();
        return (vm, padron);
    }

    private static ResultadoConsultaPadronDto Encontrado(
        string? razonSocial = "LIBRERIA EJEMPLO SRL",
        string? domicilio = "SAN MARTIN 456, CORDOBA",
        params string[] advertencias) => new()
        {
            Estado = EstadoConsultaPadronEnum.Encontrado,
            Datos = new DatosPadronDto
            {
                RazonSocialONombre = razonSocial,
                CondicionIva = CondicionIvaEnum.ResponsableInscripto,
                DomicilioFiscal = domicilio,
                ClaveActiva = true
            },
            Advertencias = advertencias
        };

    [Fact]
    public void ConsultaArca_SinServicio_NoEsVisibleNiEjecutable()
    {
        _sut.TipoDocumento = TipoDocumentoEnum.Cuit;
        _sut.NumeroDocumento = CuitValido;

        _sut.ConsultaArcaVisible.Should().BeFalse();
        _sut.ConsultarArcaCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task ConsultaArca_ServicioNoDisponible_NoEsVisible()
    {
        var (vm, _) = await CrearConPadronAsync(disponible: false);
        vm.TipoDocumento = TipoDocumentoEnum.Cuit;
        vm.NumeroDocumento = CuitValido;

        vm.ConsultaArcaVisible.Should().BeFalse();
        vm.ConsultarArcaCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task ConsultaArca_DisponibilidadLanzaExcepcion_NoEsVisible()
    {
        var padron = Substitute.For<IPadronService>();
        padron.EstaDisponibleAsync(Arg.Any<CancellationToken>()).Returns<bool>(_ => throw new InvalidOperationException("sin red"));
        var vm = new ClienteFormViewModel(padron);

        await vm.InicializarConsultaArcaAsync();

        vm.ConsultaArcaVisible.Should().BeFalse();
    }

    [Fact]
    public async Task ConsultarArca_ConDni_NoSePuedeEjecutar()
    {
        var (vm, _) = await CrearConPadronAsync();
        vm.TipoDocumento = TipoDocumentoEnum.Dni;
        vm.NumeroDocumento = "30111222";

        vm.ConsultaArcaVisible.Should().BeTrue();
        vm.ConsultarArcaCommand.CanExecute(null).Should().BeFalse();
        vm.EstadoConsultaArca.Should().Be(EstadoConsultaArcaEnum.Deshabilitada);
    }

    [Fact]
    public async Task ConsultarArca_ConCuitInvalido_NoSePuedeEjecutar()
    {
        var (vm, _) = await CrearConPadronAsync();
        vm.TipoDocumento = TipoDocumentoEnum.Cuit;
        vm.NumeroDocumento = "30712345670";

        vm.ConsultarArcaCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task ConsultarArca_ConCuitValido_SePuedeEjecutar()
    {
        var (vm, _) = await CrearConPadronAsync();
        vm.TipoDocumento = TipoDocumentoEnum.Cuit;
        vm.NumeroDocumento = CuitValido;

        vm.ConsultarArcaCommand.CanExecute(null).Should().BeTrue();
        vm.EstadoConsultaArca.Should().Be(EstadoConsultaArcaEnum.Lista);
    }

    [Fact]
    public async Task ConsultarArca_Encontrado_PrecargaLosTresCampos()
    {
        var (vm, padron) = await CrearConPadronAsync(Encontrado());
        vm.TipoDocumento = TipoDocumentoEnum.Cuit;
        vm.NumeroDocumento = CuitValido;

        await vm.ConsultarArcaCommand.ExecuteAsync(null);

        vm.RazonSocialONombre.Should().Be("LIBRERIA EJEMPLO SRL");
        vm.DomicilioFiscal.Should().Be("SAN MARTIN 456, CORDOBA");
        vm.CondicionIva.Should().Be(CondicionIvaEnum.ResponsableInscripto);
        vm.EstadoConsultaArca.Should().Be(EstadoConsultaArcaEnum.Precargado);
        vm.MensajeConsultaArca.Should().Contain("Responsable inscripto").And.Contain("Revisalos y guardá");
        vm.TieneMensajeConsultaArca.Should().BeTrue();
        await padron.Received(1).ConsultarAsync(CuitValido, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConsultarArca_EncontradoSinRazonSocial_NoPisaLoTipeado()
    {
        var (vm, _) = await CrearConPadronAsync(Encontrado(razonSocial: null, domicilio: null));
        vm.RazonSocialONombre = "Nombre tipeado";
        vm.DomicilioFiscal = "Domicilio tipeado";
        vm.TipoDocumento = TipoDocumentoEnum.Cuit;
        vm.NumeroDocumento = CuitValido;

        await vm.ConsultarArcaCommand.ExecuteAsync(null);

        vm.RazonSocialONombre.Should().Be("Nombre tipeado");
        vm.DomicilioFiscal.Should().Be("Domicilio tipeado");
        vm.CondicionIva.Should().Be(CondicionIvaEnum.ResponsableInscripto);
    }

    [Fact]
    public async Task ConsultarArca_EncontradoConAdvertencias_EstadoConAdvertenciaYMensaje()
    {
        var (vm, _) = await CrearConPadronAsync(Encontrado(advertencias: "La clave fiscal está inactiva."));
        vm.TipoDocumento = TipoDocumentoEnum.Cuit;
        vm.NumeroDocumento = CuitValido;

        await vm.ConsultarArcaCommand.ExecuteAsync(null);

        vm.EstadoConsultaArca.Should().Be(EstadoConsultaArcaEnum.ConAdvertencia);
        vm.MensajeConsultaArcaAdvertencia.Should().BeTrue();
        vm.MensajeConsultaArca.Should().Contain("La clave fiscal está inactiva.");
    }

    [Fact]
    public async Task ConsultarArca_NoEncontrado_NoTocaLoTipeadoYMuestraElMotivo()
    {
        var (vm, _) = await CrearConPadronAsync(new ResultadoConsultaPadronDto
        {
            Estado = EstadoConsultaPadronEnum.NoEncontrado,
            Motivo = "ARCA no tiene registrado ese CUIT."
        });
        vm.RazonSocialONombre = "Nombre tipeado";
        vm.CondicionIva = CondicionIvaEnum.Monotributo;
        vm.TipoDocumento = TipoDocumentoEnum.Cuit;
        vm.NumeroDocumento = CuitValido;

        await vm.ConsultarArcaCommand.ExecuteAsync(null);

        vm.EstadoConsultaArca.Should().Be(EstadoConsultaArcaEnum.SinResultado);
        vm.MensajeConsultaArca.Should().Be("ARCA no tiene registrado ese CUIT.");
        vm.RazonSocialONombre.Should().Be("Nombre tipeado");
        vm.CondicionIva.Should().Be(CondicionIvaEnum.Monotributo);
    }

    [Fact]
    public async Task ConsultarArca_NoDisponible_NoTocaLoTipeadoYPermiteReintentar()
    {
        var (vm, _) = await CrearConPadronAsync(new ResultadoConsultaPadronDto
        {
            Estado = EstadoConsultaPadronEnum.NoDisponible,
            Motivo = "No hay conexión con ARCA."
        });
        vm.RazonSocialONombre = "Nombre tipeado";
        vm.TipoDocumento = TipoDocumentoEnum.Cuit;
        vm.NumeroDocumento = CuitValido;

        await vm.ConsultarArcaCommand.ExecuteAsync(null);

        vm.EstadoConsultaArca.Should().Be(EstadoConsultaArcaEnum.Error);
        vm.MensajeConsultaArcaError.Should().BeTrue();
        vm.MensajeConsultaArca.Should().Be("No hay conexión con ARCA.");
        vm.RazonSocialONombre.Should().Be("Nombre tipeado");
        vm.ConsultarArcaCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task ConsultarArca_ServicioLanzaExcepcion_MuestraMensajeGenerico()
    {
        var (vm, padron) = await CrearConPadronAsync();
        padron.ConsultarAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<ResultadoConsultaPadronDto>(_ => throw new InvalidOperationException("boom"));
        vm.TipoDocumento = TipoDocumentoEnum.Cuit;
        vm.NumeroDocumento = CuitValido;

        await vm.ConsultarArcaCommand.ExecuteAsync(null);

        vm.EstadoConsultaArca.Should().Be(EstadoConsultaArcaEnum.Error);
        vm.MensajeConsultaArca.Should().Contain("No se pudo consultar ARCA");
    }

    [Fact]
    public async Task ConsultarArca_AlEditarElCuit_VuelveAListaYLimpiaElMensaje()
    {
        var (vm, _) = await CrearConPadronAsync(Encontrado());
        vm.TipoDocumento = TipoDocumentoEnum.Cuit;
        vm.NumeroDocumento = CuitValido;
        await vm.ConsultarArcaCommand.ExecuteAsync(null);

        vm.NumeroDocumento = "20123456786";

        vm.EstadoConsultaArca.Should().Be(EstadoConsultaArcaEnum.Lista);
        vm.MensajeConsultaArca.Should().BeNull();
        vm.TieneMensajeConsultaArca.Should().BeFalse();
    }

    [Fact]
    public async Task ConsultarArca_AlCambiarATipoDni_VuelveADeshabilitada()
    {
        var (vm, _) = await CrearConPadronAsync(Encontrado());
        vm.TipoDocumento = TipoDocumentoEnum.Cuit;
        vm.NumeroDocumento = CuitValido;
        await vm.ConsultarArcaCommand.ExecuteAsync(null);

        vm.TipoDocumento = TipoDocumentoEnum.Dni;

        vm.EstadoConsultaArca.Should().Be(EstadoConsultaArcaEnum.Deshabilitada);
        vm.MensajeConsultaArca.Should().BeNull();
    }
}
