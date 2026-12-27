using System.Net.Http;
using FluentAssertions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.App.Services;
using Retail.App.UnitTests.Helpers;
using Retail.App.ViewModels.Ajustes;
using Retail.Application.DTOs.Actualizaciones;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

/// <summary>
/// Sección "Actualizaciones" de Ajustes (Track 6.8, AU-9, AU-16, AU-20). El reloj fijo usa la zona de Argentina (UTC-3).
/// </summary>
public class ActualizacionesViewModelTests
{
    private const int IdGerente = 7;

    // 17:00 hora local del 3/12/2026: las 22:00 de hoy todavía no pasaron.
    private static readonly DateTimeOffset s_ahoraTarde = new(2026, 12, 3, 20, 0, 0, TimeSpan.Zero);

    private readonly IActualizacionService _servicio = Substitute.For<IActualizacionService>();
    private readonly ICurrentUserSession _sesion = Substitute.For<ICurrentUserSession>();
    private readonly IActualizacionDialogService _dialogos = Substitute.For<IActualizacionDialogService>();

    public ActualizacionesViewModelTests()
    {
        _sesion.EsGerente.Returns(true);
        _sesion.IdUsuario.Returns(IdGerente);
        _servicio.ListarAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
        _servicio.ConsultarAsync(Arg.Any<CancellationToken>()).Returns(VersionNueva());
        _dialogos.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        _servicio.AprobarAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Registro(1, EstadoActualizacionEnum.Aprobada));
    }

    private ActualizacionesViewModel CrearViewModel(DateTimeOffset? ahoraUtc = null)
    {
        return new ActualizacionesViewModel(_servicio, _sesion, _dialogos, new RelojDePrueba(ahoraUtc ?? s_ahoraTarde));
    }

    private static ActualizacionDisponibleDto VersionNueva()
    {
        return new ActualizacionDisponibleDto("1.3.0", "1.4.0", new DateTimeOffset(2026, 12, 2, 13, 30, 0, TimeSpan.Zero), "Mejoras del tablero", false, true);
    }

    private static RegistroActualizacionDto Registro(int id, EstadoActualizacionEnum estado, string version = "1.4.0")
    {
        return new RegistroActualizacionDto
        {
            IdRegistroActualizacion = id,
            Version = version,
            Estado = estado,
            FechaProgramadaUtc = new DateTime(2026, 12, 4, 1, 0, 0, DateTimeKind.Utc),
            IdUsuarioAprobo = IdGerente,
            NombreUsuarioAprobo = "lkruzolek",
            FechaAprobacionUtc = new DateTime(2026, 12, 3, 20, 0, 0, DateTimeKind.Utc),
        };
    }

    [Fact]
    public async Task CargarAsync_SinConfigurar_MuestraElMensajeYSigueMostrandoElHistorial()
    {
        // Arrange
        _servicio.ConsultarAsync(Arg.Any<CancellationToken>()).Returns((ActualizacionDisponibleDto?)null);
        _servicio.ListarAsync(10, Arg.Any<CancellationToken>()).Returns([Registro(1, EstadoActualizacionEnum.Aplicada, "1.3.0")]);
        var viewModel = CrearViewModel();

        // Act
        await viewModel.CargarAsync();

        // Assert
        viewModel.MensajeEstado.Should().Be("Las actualizaciones automáticas no están configuradas en esta PC (Actualizaciones:UrlBase).");
        viewModel.MensajeEstadoEsAdvertencia.Should().BeFalse();
        viewModel.PuedeAprobar.Should().BeFalse();
        viewModel.Historial.Should().ContainSingle();
    }

    [Fact]
    public async Task CargarAsync_VersionAlDia_MuestraEstaAlDiaSinAprobar()
    {
        // Arrange
        _servicio.ConsultarAsync(Arg.Any<CancellationToken>())
            .Returns(new ActualizacionDisponibleDto("1.4.0", "1.4.0", DateTimeOffset.UtcNow, null, false, false));
        var viewModel = CrearViewModel();

        // Act
        await viewModel.CargarAsync();

        // Assert
        viewModel.EstaAlDia.Should().BeTrue();
        viewModel.HayVersionNueva.Should().BeFalse();
        viewModel.PuedeAprobar.Should().BeFalse();
        viewModel.VersionInstalada.Should().Be("1.4.0");
    }

    [Fact]
    public async Task CargarAsync_VersionNueva_PermiteAprobarYMuestraLaVersion()
    {
        // Arrange
        var viewModel = CrearViewModel();

        // Act
        await viewModel.CargarAsync();

        // Assert
        viewModel.HayVersionNueva.Should().BeTrue();
        viewModel.PuedeAprobar.Should().BeTrue();
        viewModel.VersionInstalada.Should().Be("1.3.0");
        viewModel.TextoDisponible.Should().Contain("1.4.0");
        viewModel.Notas.Should().Be("Mejoras del tablero");
    }

    [Fact]
    public async Task CargarAsync_ErrorDeRed_AvisaYSigueMostrandoElHistorial()
    {
        // Arrange
        _servicio.ConsultarAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("sin red"));
        _servicio.ListarAsync(10, Arg.Any<CancellationToken>()).Returns([Registro(1, EstadoActualizacionEnum.Fallida)]);
        var viewModel = CrearViewModel();

        // Act
        await viewModel.CargarAsync();

        // Assert
        viewModel.MensajeEstado.Should().Be("No se pudo consultar el servidor de actualizaciones.");
        viewModel.MensajeEstadoEsAdvertencia.Should().BeTrue();
        viewModel.PuedeAprobar.Should().BeFalse();
        viewModel.Historial.Should().ContainSingle();
    }

    [Fact]
    public async Task CargarAsync_ManifiestoInvalido_MuestraSuMensajeComoAdvertencia()
    {
        // Arrange
        _servicio.ConsultarAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new ManifiestoInvalidoException("La firma del manifiesto no es válida."));
        _servicio.ListarAsync(10, Arg.Any<CancellationToken>()).Returns([Registro(1, EstadoActualizacionEnum.Aplicada)]);
        var viewModel = CrearViewModel();

        // Act
        await viewModel.CargarAsync();

        // Assert
        viewModel.MensajeEstado.Should().Be("La firma del manifiesto no es válida.");
        viewModel.MensajeEstadoEsAdvertencia.Should().BeTrue();
        viewModel.Historial.Should().ContainSingle();
    }

    [Fact]
    public async Task ActualizarEstaNoche_HoraTodaviaNoPaso_ProgramaHoyEnUtc()
    {
        // Arrange
        var viewModel = CrearViewModel();
        await viewModel.CargarAsync();
        viewModel.HoraSeleccionada.Should().Be(new TimeOnly(22, 0));

        // Act
        await viewModel.ActualizarEstaNocheCommand.ExecuteAsync(null);

        // Assert: 22:00 locales (UTC-3) del 3/12 son la 01:00 UTC del 4/12.
        await _servicio.Received(1).AprobarAsync(
            IdGerente,
            "1.4.0",
            new DateTime(2026, 12, 4, 1, 0, 0),
            true,
            Arg.Any<CancellationToken>());
        _dialogos.Received(1).MostrarAviso(Arg.Any<string>(), TipoAvisoFlotanteEnum.Exito, Arg.Any<TimeSpan?>());
        _dialogos.DidNotReceive().CerrarParaActualizar();
    }

    [Fact]
    public async Task ActualizarEstaNoche_HoraYaPaso_ProgramaParaManiana()
    {
        // Arrange: son las 23:00 locales del 3/12 y la hora elegida (22:00) ya pasó.
        var viewModel = CrearViewModel(new DateTimeOffset(2026, 12, 4, 2, 0, 0, TimeSpan.Zero));
        await viewModel.CargarAsync();

        // Act
        await viewModel.ActualizarEstaNocheCommand.ExecuteAsync(null);

        // Assert
        await _servicio.Received(1).AprobarAsync(
            IdGerente,
            "1.4.0",
            new DateTime(2026, 12, 5, 1, 0, 0),
            true,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarAhora_ConfirmaYApruebaParaAhoraAvisandoTerminales()
    {
        // Arrange
        var viewModel = CrearViewModel();
        await viewModel.CargarAsync();

        // Act
        await viewModel.ActualizarAhoraCommand.ExecuteAsync(null);

        // Assert
        _dialogos.Received(1).Confirmar(
            "Actualizar ahora",
            Arg.Is<string>(m => m.Contains("se cierra ahora mismo en todas las terminales") && m.Contains("se pierden")));
        await _servicio.Received(1).AprobarAsync(
            IdGerente,
            "1.4.0",
            null,
            true,
            Arg.Any<CancellationToken>());
        _dialogos.Received(1).CerrarParaActualizar();
    }

    [Fact]
    public async Task ActualizarAhora_ElServicioRechaza_MuestraElErrorYNoCierraRetail()
    {
        // Arrange
        _servicio.AprobarAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new DomainException("No se pudo iniciar la tarea."));
        var viewModel = CrearViewModel();
        await viewModel.CargarAsync();

        // Act
        await viewModel.ActualizarAhoraCommand.ExecuteAsync(null);

        // Assert
        _dialogos.Received(1).MostrarError(Arg.Any<string>(), "No se pudo iniciar la tarea.");
        _dialogos.DidNotReceive().CerrarParaActualizar();
    }

    [Fact]
    public async Task ActualizarAhora_SinConfirmar_NoAprueba()
    {
        // Arrange
        _dialogos.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(false);
        var viewModel = CrearViewModel();
        await viewModel.CargarAsync();

        // Act
        await viewModel.ActualizarAhoraCommand.ExecuteAsync(null);

        // Assert
        await _servicio.DidNotReceive().AprobarAsync(
            Arg.Any<int>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarEstaNoche_ElServicioRechaza_MuestraElErrorEnUnModalYNoAvisaExito()
    {
        // Arrange
        _servicio.AprobarAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<DateTime?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new DomainException("Ya hay una actualización aprobada."));
        var viewModel = CrearViewModel();
        await viewModel.CargarAsync();

        // Act
        await viewModel.ActualizarEstaNocheCommand.ExecuteAsync(null);

        // Assert
        _dialogos.Received(1).MostrarError(Arg.Any<string>(), "Ya hay una actualización aprobada.");
        _dialogos.DidNotReceive().MostrarAviso(Arg.Any<string>(), Arg.Any<TipoAvisoFlotanteEnum>(), Arg.Any<TimeSpan?>());
        viewModel.EstaOcupado.Should().BeFalse();
    }

    [Fact]
    public async Task CargarAsync_ConAprobacionPendiente_LaDestacaYOcultaLasAccionesDeAprobar()
    {
        // Arrange
        _servicio.ListarAsync(10, Arg.Any<CancellationToken>()).Returns(
        [
            Registro(5, EstadoActualizacionEnum.Aprobada),
            Registro(4, EstadoActualizacionEnum.Aplicada, "1.3.0"),
        ]);
        var viewModel = CrearViewModel();

        // Act
        await viewModel.CargarAsync();

        // Assert
        viewModel.HayAprobacionPendiente.Should().BeTrue();
        viewModel.Pendiente!.IdRegistro.Should().Be(5);
        viewModel.Pendiente.AprobadaPor.Should().Be("lkruzolek");
        viewModel.Pendiente.Programada.Should().StartWith(ConversionHora.AHoraLocal(new DateTime(2026, 12, 4, 1, 0, 0)).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture));
        viewModel.PuedeAprobar.Should().BeFalse();
        viewModel.Historial.Should().HaveCount(2);
    }

    [Fact]
    public async Task Cancelar_ConfirmaYCancelaLaAprobacionPendienteYRecarga()
    {
        // Arrange
        _servicio.ListarAsync(10, Arg.Any<CancellationToken>()).Returns(
            [Registro(5, EstadoActualizacionEnum.Aprobada)],
            [Registro(5, EstadoActualizacionEnum.Cancelada)]);
        var viewModel = CrearViewModel();
        await viewModel.CargarAsync();

        // Act
        await viewModel.CancelarCommand.ExecuteAsync(null);

        // Assert
        _dialogos.Received(1).Confirmar("Cancelar actualización", Arg.Any<string>());
        await _servicio.Received(1).CancelarAsync(IdGerente, 5, Arg.Any<CancellationToken>());
        _dialogos.Received(1).MostrarAviso(Arg.Any<string>(), TipoAvisoFlotanteEnum.Exito, Arg.Any<TimeSpan?>());
        viewModel.HayAprobacionPendiente.Should().BeFalse();
        viewModel.PuedeAprobar.Should().BeTrue();
    }

    [Fact]
    public async Task Cancelar_SinConfirmar_NoCancela()
    {
        // Arrange
        _servicio.ListarAsync(10, Arg.Any<CancellationToken>()).Returns([Registro(5, EstadoActualizacionEnum.Aprobada)]);
        _dialogos.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(false);
        var viewModel = CrearViewModel();
        await viewModel.CargarAsync();

        // Act
        await viewModel.CancelarCommand.ExecuteAsync(null);

        // Assert
        await _servicio.DidNotReceive().CancelarAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CargarAsync_UsuarioNoGerente_NoEsVisibleNiConsultaNada()
    {
        // Arrange
        _sesion.EsGerente.Returns(false);
        var viewModel = CrearViewModel();

        // Act
        await viewModel.CargarAsync();

        // Assert
        viewModel.Visible.Should().BeFalse();
        await _servicio.DidNotReceive().ConsultarAsync(Arg.Any<CancellationToken>());
        await _servicio.DidNotReceive().ListarAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CargarAsync_Registro_ConvierteLasFechasAHoraLocal()
    {
        // Arrange
        _servicio.ListarAsync(10, Arg.Any<CancellationToken>()).Returns([Registro(1, EstadoActualizacionEnum.Aplicada)]);
        var viewModel = CrearViewModel();

        // Act
        await viewModel.CargarAsync();

        // Assert
        var fila = viewModel.Historial[0];
        fila.Programada.Should().EndWith(ConversionHora.AHoraLocal(new DateTime(2026, 12, 4, 1, 0, 0)).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture));
        fila.Finalizada.Should().Be("—");
        fila.VersionAnterior.Should().Be("—");
        fila.TieneDetalle.Should().BeFalse();
    }
}
