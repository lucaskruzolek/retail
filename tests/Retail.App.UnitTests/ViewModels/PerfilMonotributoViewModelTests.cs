using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.App.Services;
using Retail.App.ViewModels.Ajustes;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

/// <summary>Tarjeta "Monotributo" de Ajustes: perfil declarado del comercio (Módulo 5.7, MM-06).</summary>
public class PerfilMonotributoViewModelTests
{
    private const int IdGerente = 7;

    private readonly IConfiguracionComercialService _configuracion = Substitute.For<IConfiguracionComercialService>();
    private readonly ICurrentUserSession _session = Substitute.For<ICurrentUserSession>();

    private PerfilMonotributoViewModel CrearViewModel(bool esGerente = true, bool esMonotributo = true)
    {
        _session.EsGerente.Returns(esGerente);
        _session.IdUsuario.Returns(IdGerente);
        return new PerfilMonotributoViewModel(_configuracion, _session) { EsMonotributo = esMonotributo };
    }

    [Fact]
    public async Task CargarAsync_PerfilGuardado_MuestraLosValoresConFormatoArgentino()
    {
        // Arrange
        _configuracion.ObtenerPerfilMonotributoAsync(Arg.Any<CancellationToken>())
            .Returns(new PerfilMonotributoDto('C', 120.5m, 3330m, 1500000m));
        var viewModel = CrearViewModel();

        // Act
        await viewModel.CargarAsync();

        // Assert
        viewModel.CategoriaSeleccionada.Should().Be("C");
        viewModel.Superficie.Should().Be("120,5");
        viewModel.Energia.Should().Be("3.330");
        viewModel.Alquileres.Should().Be("1.500.000,00");
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void Visible_SegunRolYCondicionFiscal_SoloGerenteConEmisorMonotributo(bool esGerente, bool esMonotributo, bool esperado)
    {
        // Arrange & Act
        var viewModel = CrearViewModel(esGerente, esMonotributo);

        // Assert
        viewModel.Visible.Should().Be(esperado);
    }

    [Fact]
    public async Task CargarAsync_EmisorNoMonotributo_NoConsultaElServicio()
    {
        // Arrange
        var viewModel = CrearViewModel(esMonotributo: false);

        // Act
        await viewModel.CargarAsync();

        // Assert
        await _configuracion.DidNotReceive().ObtenerPerfilMonotributoAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void EsMonotributo_AlCambiar_NotificaLaVisibilidad()
    {
        // Arrange
        var viewModel = CrearViewModel(esMonotributo: false);
        var notificadas = new List<string?>();
        viewModel.PropertyChanged += (_, e) => notificadas.Add(e.PropertyName);

        // Act
        viewModel.EsMonotributo = true;

        // Assert
        notificadas.Should().Contain(nameof(PerfilMonotributoViewModel.Visible));
        viewModel.Visible.Should().BeTrue();
    }

    [Fact]
    public async Task Guardar_ValoresValidos_EnviaElPerfilConElActor()
    {
        // Arrange
        var viewModel = CrearViewModel();
        viewModel.CategoriaSeleccionada = "D";
        viewModel.Superficie = "85,5";
        viewModel.Energia = "10.000";
        viewModel.Alquileres = "2.500.000,50";

        // Act
        await viewModel.GuardarCommand.ExecuteAsync(null);

        // Assert
        await _configuracion.Received(1).CambiarPerfilMonotributoAsync(
            IdGerente,
            Arg.Is<PerfilMonotributoDto>(p => p == new PerfilMonotributoDto('D', 85.5m, 10000m, 2500000.50m)),
            Arg.Any<CancellationToken>());
        viewModel.Mensaje.Should().Be("Perfil del monotributo guardado.");
        viewModel.MensajeEsError.Should().BeFalse();
    }

    [Fact]
    public async Task Guardar_NumeroInvalido_MuestraErrorYNoLlamaAlServicio()
    {
        // Arrange
        var viewModel = CrearViewModel();
        viewModel.CategoriaSeleccionada = "A";
        viewModel.Superficie = "abc";
        viewModel.Energia = "0";
        viewModel.Alquileres = "0";

        // Act
        await viewModel.GuardarCommand.ExecuteAsync(null);

        // Assert
        viewModel.MensajeEsError.Should().BeTrue();
        await _configuracion.DidNotReceive().CambiarPerfilMonotributoAsync(
            Arg.Any<int>(),
            Arg.Any<PerfilMonotributoDto>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Guardar_ErrorDeValidacionDelServicio_MuestraLosMensajes()
    {
        // Arrange
        _configuracion
            .CambiarPerfilMonotributoAsync(Arg.Any<int>(), Arg.Any<PerfilMonotributoDto>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ValidationException([new ValidationFailure("Superficie", "La superficie no puede ser negativa.")]));
        var viewModel = CrearViewModel();
        viewModel.CategoriaSeleccionada = "A";
        viewModel.Superficie = "1";
        viewModel.Energia = "1";
        viewModel.Alquileres = "1";

        // Act
        await viewModel.GuardarCommand.ExecuteAsync(null);

        // Assert
        viewModel.Mensaje.Should().Be("La superficie no puede ser negativa.");
        viewModel.MensajeEsError.Should().BeTrue();
        viewModel.EstaGuardando.Should().BeFalse();
    }

    [Fact]
    public async Task Guardar_ErrorDeAutorizacion_MuestraElMensajeDelServicio()
    {
        // Arrange
        _configuracion
            .CambiarPerfilMonotributoAsync(Arg.Any<int>(), Arg.Any<PerfilMonotributoDto>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperacionNoAutorizadaException("Solo el Gerente puede cambiar el perfil."));
        var viewModel = CrearViewModel();
        viewModel.CategoriaSeleccionada = "A";
        viewModel.Superficie = "1";
        viewModel.Energia = "1";
        viewModel.Alquileres = "1";

        // Act
        await viewModel.GuardarCommand.ExecuteAsync(null);

        // Assert
        viewModel.Mensaje.Should().Be("Solo el Gerente puede cambiar el perfil.");
        viewModel.MensajeEsError.Should().BeTrue();
    }

    [Fact]
    public void GuardarCommand_SinCategoriaOSinVisibilidad_NoSePuedeEjecutar()
    {
        // Arrange
        var visible = CrearViewModel();
        var oculto = CrearViewModel(esMonotributo: false);
        oculto.CategoriaSeleccionada = "A";

        // Act & Assert
        visible.GuardarCommand.CanExecute(null).Should().BeFalse("no hay categoría elegida");
        visible.CategoriaSeleccionada = "B";
        visible.GuardarCommand.CanExecute(null).Should().BeTrue();
        oculto.GuardarCommand.CanExecute(null).Should().BeFalse("el emisor no es Monotributo");
    }
}
