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

/// <summary>Tarjeta "Escala de categorías del monotributo" de Ajustes (Módulo 5.7, MM-03 a MM-05 y MM-17).</summary>
public class EscalaMonotributoViewModelTests
{
    private const int IdGerente = 7;

    private readonly IEscalaMonotributoService _escalas = Substitute.For<IEscalaMonotributoService>();
    private readonly ICurrentUserSession _session = Substitute.For<ICurrentUserSession>();

    private static EscalaMonotributoDto Escala(int id, DateOnly vigenteDesde, decimal? porcentaje = 80m)
    {
        var categorias = "ABCDEFGHIJK"
            .Select((letra, i) => new CategoriaMonotributoDto(letra, 1_000_000m * (i + 1) + 0.45m, 30 + i * 10, 3000 + i * 1000, 2_000_000.50m + i))
            .ToList();

        return new EscalaMonotributoDto
        {
            Id = id,
            VigenteDesde = vigenteDesde,
            Fuente = "ARCA, consultada el 2026-12-01",
            PrecioUnitarioMaximo = 716840.77m,
            PorcentajeComprasExclusion = porcentaje,
            Categorias = categorias,
        };
    }

    private EscalaMonotributoViewModel CrearViewModel(
        EscalaMonotributoDto vigente,
        IReadOnlyList<EscalaMonotributoDto>? historial = null,
        DateTimeOffset? ahora = null,
        bool esGerente = true,
        bool esMonotributo = true)
    {
        _session.EsGerente.Returns(esGerente);
        _session.IdUsuario.Returns(IdGerente);
        _escalas.ObtenerVigenteAsync(IdGerente, Arg.Any<CancellationToken>()).Returns(vigente);
        _escalas.ListarAsync(IdGerente, Arg.Any<CancellationToken>()).Returns(historial ?? [vigente]);

        var reloj = new RelojFijo(ahora ?? new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        return new EscalaMonotributoViewModel(_escalas, _session, reloj: reloj) { EsMonotributo = esMonotributo };
    }

    [Fact]
    public async Task CargarAsync_ConHistorial_SeleccionaLaVigenteYListaLasEscalasDeLaMasNuevaALaMasVieja()
    {
        // Arrange
        var vieja = Escala(1, new DateOnly(2026, 2, 1));
        var vigente = Escala(2, new DateOnly(2026, 8, 1));
        var viewModel = CrearViewModel(vigente, [vieja, vigente]);

        // Act
        await viewModel.CargarAsync();

        // Assert
        viewModel.VigenteDesdeTexto.Should().Be("Vigente desde 01/08/2026");
        viewModel.FuenteVigente.Should().Be("ARCA, consultada el 2026-12-01");
        viewModel.Opciones.Select(o => o.Id).Should().Equal(2, 1);
        viewModel.Opciones[0].Texto.Should().Be("01/08/2026 (vigente)");
        viewModel.Opciones[1].Texto.Should().Be("01/02/2026");
        viewModel.EscalaSeleccionada!.Id.Should().Be(2);
        viewModel.Filas.Should().HaveCount(11);
        viewModel.Filas[0].Letra.Should().Be('A');
        viewModel.Filas[0].TopeIngresos.Should().Be("1.000.000,45");
        viewModel.Filas[10].Letra.Should().Be('K');
        viewModel.PrecioUnitarioMaximo.Should().Be("716.840,77");
        viewModel.PorcentajeCompras.Should().Be("80");
    }

    [Fact]
    public async Task CargarAsync_SinPorcentajeDeCompras_DejaElCampoVacio()
    {
        // Arrange
        var viewModel = CrearViewModel(Escala(1, new DateOnly(2026, 8, 1), porcentaje: null));

        // Act
        await viewModel.CargarAsync();

        // Assert
        viewModel.PorcentajeCompras.Should().BeEmpty();
    }

    [Theory]
    [InlineData(2026, 12, 1, false)]
    [InlineData(2027, 2, 1, false)]
    [InlineData(2027, 2, 2, true)]
    [InlineData(2027, 6, 1, true)]
    public async Task CargarAsync_AntiguedadDeLaVigente_AvisaSoloPasadosSeisMeses(int anio, int mes, int dia, bool desactualizada)
    {
        // Arrange
        var ahora = new DateTimeOffset(anio, mes, dia, 12, 0, 0, TimeSpan.Zero);
        var viewModel = CrearViewModel(Escala(1, new DateOnly(2026, 8, 1)), ahora: ahora);

        // Act
        await viewModel.CargarAsync();

        // Assert
        viewModel.EscalaDesactualizada.Should().Be(desactualizada);
        viewModel.AvisoDesactualizada.Should().Be("La escala tiene más de 6 meses. ARCA la actualiza en febrero y agosto: cargá la nueva.");
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void Visible_SegunRolYCondicionFiscal_SoloGerenteConEmisorMonotributo(bool esGerente, bool esMonotributo, bool esperado)
    {
        // Arrange & Act
        var viewModel = CrearViewModel(Escala(1, new DateOnly(2026, 8, 1)), esGerente: esGerente, esMonotributo: esMonotributo);

        // Assert
        viewModel.Visible.Should().Be(esperado);
    }

    [Fact]
    public async Task CargarAsync_EmisorNoMonotributo_NoConsultaElServicio()
    {
        // Arrange
        var viewModel = CrearViewModel(Escala(1, new DateOnly(2026, 8, 1)), esMonotributo: false);

        // Act
        await viewModel.CargarAsync();

        // Assert
        await _escalas.DidNotReceive().ObtenerVigenteAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
        viewModel.Filas.Should().BeEmpty();
    }

    [Fact]
    public async Task Guardar_ConValoresEditados_ArmaElDtoConLasOnceCategorias()
    {
        // Arrange
        var vigente = Escala(2, new DateOnly(2026, 8, 1));
        var viewModel = CrearViewModel(vigente);
        await viewModel.CargarAsync();
        viewModel.Filas[0].TopeIngresos = "13.000.000,10";
        viewModel.Filas[10].EnergiaKwh = "21.000";
        viewModel.PrecioUnitarioMaximo = "800.000,00";
        viewModel.PorcentajeCompras = string.Empty;
        viewModel.Fuente = "  ARCA, febrero 2027  ";
        _escalas.ActualizarAsync(IdGerente, 2, Arg.Any<ActualizarEscalaMonotributoDto>(), Arg.Any<CancellationToken>()).Returns(vigente);

        // Act
        await viewModel.GuardarCommand.ExecuteAsync(null);

        // Assert
        await _escalas.Received(1).ActualizarAsync(
            IdGerente,
            2,
            Arg.Is<ActualizarEscalaMonotributoDto>(d =>
                d.Categorias.Count == 11
                && d.Categorias[0] == new CategoriaMonotributoDto('A', 13_000_000.10m, 30m, 3000m, 2_000_000.50m)
                && d.Categorias[10].EnergiaKwh == 21_000m
                && d.PrecioUnitarioMaximo == 800_000m
                && d.PorcentajeComprasExclusion == null
                && d.Fuente == "ARCA, febrero 2027"),
            Arg.Any<CancellationToken>());
        viewModel.Mensaje.Should().Be("Escala guardada.");
        viewModel.MensajeEsError.Should().BeFalse();
    }

    [Fact]
    public async Task Guardar_ValorNoNumerico_IndicaLaCategoriaYNoLlamaAlServicio()
    {
        // Arrange
        var viewModel = CrearViewModel(Escala(2, new DateOnly(2026, 8, 1)));
        await viewModel.CargarAsync();
        viewModel.Filas[2].SuperficieM2 = "sesenta";

        // Act
        await viewModel.GuardarCommand.ExecuteAsync(null);

        // Assert
        viewModel.Mensaje.Should().Contain("categoría C");
        viewModel.MensajeEsError.Should().BeTrue();
        await _escalas.DidNotReceive().ActualizarAsync(
            Arg.Any<int>(),
            Arg.Any<int>(),
            Arg.Any<ActualizarEscalaMonotributoDto>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Guardar_ErrorDeValidacion_MuestraCadaMensajeSinRepetir()
    {
        // Arrange
        var viewModel = CrearViewModel(Escala(2, new DateOnly(2026, 8, 1)));
        await viewModel.CargarAsync();
        _escalas
            .ActualizarAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<ActualizarEscalaMonotributoDto>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ValidationException(
            [
                new ValidationFailure("Fuente", "La fuente es obligatoria."),
                new ValidationFailure("PrecioUnitarioMaximo", "El precio máximo debe ser mayor que cero."),
                new ValidationFailure("PrecioUnitarioMaximo", "El precio máximo debe ser mayor que cero."),
            ]));

        // Act
        await viewModel.GuardarCommand.ExecuteAsync(null);

        // Assert
        viewModel.Mensaje.Should().Be("La fuente es obligatoria.\nEl precio máximo debe ser mayor que cero.");
        viewModel.MensajeEsError.Should().BeTrue();
        viewModel.EstaOcupado.Should().BeFalse();
    }

    [Fact]
    public async Task Guardar_ErrorDeDominio_MuestraElMensajeDelDominio()
    {
        // Arrange
        var viewModel = CrearViewModel(Escala(2, new DateOnly(2026, 8, 1)));
        await viewModel.CargarAsync();
        _escalas
            .ActualizarAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<ActualizarEscalaMonotributoDto>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new DomainException("Los topes no pueden decrecer entre categorías."));

        // Act
        await viewModel.GuardarCommand.ExecuteAsync(null);

        // Assert
        viewModel.Mensaje.Should().Be("Los topes no pueden decrecer entre categorías.");
        viewModel.MensajeEsError.Should().BeTrue();
    }

    [Fact]
    public async Task MostrarNueva_ConVigente_ProponeLaFechaDeLaProximaActualizacionYLaDejaCrear()
    {
        // Arrange
        var viewModel = CrearViewModel(Escala(2, new DateOnly(2026, 8, 1)));
        await viewModel.CargarAsync();
        viewModel.CrearNuevaCommand.CanExecute(null).Should().BeFalse("el panel de la escala nueva todavía no está abierto");

        // Act
        viewModel.MostrarNuevaCommand.Execute(null);

        // Assert
        viewModel.CreandoNueva.Should().BeTrue();
        viewModel.FechaNueva.Should().Be(new DateTime(2027, 2, 1));
        viewModel.CrearNuevaCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task CrearNueva_ConFecha_LlamaAlServicioYSeleccionaLaNuevaParaEditar()
    {
        // Arrange
        var vigente = Escala(2, new DateOnly(2026, 8, 1));
        var nueva = Escala(3, new DateOnly(2027, 2, 1));
        var viewModel = CrearViewModel(vigente);
        await viewModel.CargarAsync();
        viewModel.MostrarNuevaCommand.Execute(null);
        viewModel.FechaNueva = new DateTime(2027, 2, 1);
        _escalas.CrearDesdeVigenteAsync(IdGerente, new DateOnly(2027, 2, 1), Arg.Any<CancellationToken>()).Returns(nueva);
        _escalas.ListarAsync(IdGerente, Arg.Any<CancellationToken>()).Returns([vigente, nueva]);

        // Act
        await viewModel.CrearNuevaCommand.ExecuteAsync(null);

        // Assert
        await _escalas.Received(1).CrearDesdeVigenteAsync(IdGerente, new DateOnly(2027, 2, 1), Arg.Any<CancellationToken>());
        viewModel.CreandoNueva.Should().BeFalse();
        viewModel.EscalaSeleccionada!.Id.Should().Be(3);
        viewModel.Opciones.Select(o => o.Id).Should().Equal(3, 2);
        viewModel.MensajeEsError.Should().BeFalse();
    }

    [Fact]
    public async Task CrearNueva_FechaNoPosterior_MuestraElErrorDelDominioYDejaElPanelAbierto()
    {
        // Arrange
        var viewModel = CrearViewModel(Escala(2, new DateOnly(2026, 8, 1)));
        await viewModel.CargarAsync();
        viewModel.MostrarNuevaCommand.Execute(null);
        _escalas
            .CrearDesdeVigenteAsync(Arg.Any<int>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new DomainException("La fecha debe ser posterior a la de la escala vigente."));

        // Act
        await viewModel.CrearNuevaCommand.ExecuteAsync(null);

        // Assert
        viewModel.Mensaje.Should().Be("La fecha debe ser posterior a la de la escala vigente.");
        viewModel.MensajeEsError.Should().BeTrue();
        viewModel.CreandoNueva.Should().BeTrue();
    }

    [Fact]
    public async Task CancelarNueva_CierraElPanel()
    {
        // Arrange
        var viewModel = CrearViewModel(Escala(2, new DateOnly(2026, 8, 1)));
        await viewModel.CargarAsync();
        viewModel.MostrarNuevaCommand.Execute(null);

        // Act
        viewModel.CancelarNuevaCommand.Execute(null);

        // Assert
        viewModel.CreandoNueva.Should().BeFalse();
    }

    [Fact]
    public async Task CargarAsync_ErrorInesperado_MuestraUnMensajeGenerico()
    {
        // Arrange
        var viewModel = CrearViewModel(Escala(2, new DateOnly(2026, 8, 1)));
        _escalas.ObtenerVigenteAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("boom"));

        // Act
        await viewModel.CargarAsync();

        // Assert
        viewModel.Mensaje.Should().Be("No se pudo leer la escala del monotributo.");
        viewModel.MensajeEsError.Should().BeTrue();
    }

    /// <summary>Reloj detenido en UTC, para probar la antigüedad de la escala sin depender de la fecha de la máquina.</summary>
    private sealed class RelojFijo(DateTimeOffset ahora) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => ahora;
    }
}
