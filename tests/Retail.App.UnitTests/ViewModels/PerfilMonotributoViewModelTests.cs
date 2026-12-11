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
    public async Task CargarAsync_PerfilGuardado_SeleccionaLaCategoriaDeclarada()
    {
        // Arrange
        _configuracion.ObtenerPerfilMonotributoAsync(Arg.Any<CancellationToken>())
            .Returns(new PerfilMonotributoDto('C'));
        var viewModel = CrearViewModel();

        // Act
        await viewModel.CargarAsync();

        // Assert
        viewModel.CategoriaSeleccionada.Should().Be("C");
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
    public async Task Guardar_ConCategoriaSeleccionada_EnviaElPerfilConElActor()
    {
        // Arrange
        var viewModel = CrearViewModel();
        viewModel.CategoriaSeleccionada = "D";

        // Act
        await viewModel.GuardarCommand.ExecuteAsync(null);

        // Assert
        await _configuracion.Received(1).CambiarPerfilMonotributoAsync(
            IdGerente,
            Arg.Is<PerfilMonotributoDto>(p => p == new PerfilMonotributoDto('D')),
            Arg.Any<CancellationToken>());
        viewModel.Mensaje.Should().Be("Perfil del monotributo guardado.");
        viewModel.MensajeEsError.Should().BeFalse();
    }

    [Fact]
    public async Task Guardar_ErrorDeValidacionDelServicio_MuestraLosMensajes()
    {
        // Arrange
        _configuracion
            .CambiarPerfilMonotributoAsync(Arg.Any<int>(), Arg.Any<PerfilMonotributoDto>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ValidationException([new ValidationFailure("Categoria", "Elija la categoría del monotributo, de A a K.")]));
        var viewModel = CrearViewModel();
        viewModel.CategoriaSeleccionada = "A";

        // Act
        await viewModel.GuardarCommand.ExecuteAsync(null);

        // Assert
        viewModel.Mensaje.Should().Be("Elija la categoría del monotributo, de A a K.");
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
