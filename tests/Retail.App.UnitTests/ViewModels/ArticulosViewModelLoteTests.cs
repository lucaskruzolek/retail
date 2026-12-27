using FluentAssertions;
using NSubstitute;
using Retail.App.Services;
using Retail.App.ViewModels.Articulos;
using Retail.Application.DTOs.Articulos;
using Retail.Application.Interfaces.Services;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

/// <summary>Baja y cambio de rubro o categoría de los artículos seleccionados (RF-04, RF-06).</summary>
public class ArticulosViewModelLoteTests
{
    private readonly IInventarioService _inventario = Substitute.For<IInventarioService>();
    private readonly IRubroService _rubros = Substitute.For<IRubroService>();
    private readonly IArticuloDialogService _dialogos = Substitute.For<IArticuloDialogService>();

    private ArticulosViewModel CrearConDosSeleccionados()
    {
        _inventario.ListarCategoriasAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<CategoriaDto>>([new() { IdCategoria = 1, NombreCategoria = "Escolar", IdRubro = 7 }]));
        _rubros.ListarAsync(null, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<RubroDto>>([new() { IdRubro = 7, NombreRubro = "Librería" }]));
        _inventario.ListarArticulosPaginadosAsync(Arg.Any<ConsultaArticulosDto>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ArticulosPaginadosDto()));

        var sut = new ArticulosViewModel(_inventario, _dialogos, rubroService: _rubros);
        foreach (var id in new[] { 1, 2 })
        {
            var articulo = new ArticuloDto
            {
                IdArticulo = id,
                Descripcion = $"Artículo {id}",
                IdCategoria = 1,
                CostoReposicion = 10m,
                PorcentajeGanancia = 50m,
                PrecioVenta = 15m,
                StockActual = 1,
                StockMinimo = 0,
                EsServicio = false
            };
            sut.Articulos.Add(new ArticuloFila(articulo) { EstaSeleccionado = true });
        }

        return sut;
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task EliminarSeleccionados_SegunLaConfirmacion_DaDeBajaElGrupo(bool confirma, int llamadas)
    {
        var sut = CrearConDosSeleccionados();
        _dialogos.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(confirma);

        await sut.EliminarSeleccionadosCommand.ExecuteAsync(null);

        await _inventario.Received(llamadas).BajaArticulosAsync(
            Arg.Is<IReadOnlyCollection<int>>(ids => ids.Sum() == 3 && ids.Count == 2),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarCategoriaSeleccionados_CategoriaElegida_ProponeElRubroComunYLaAsigna()
    {
        var sut = CrearConDosSeleccionados();
        _dialogos.MostrarDialogoCambiarCategoria(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IReadOnlyList<RubroDto>>(), Arg.Any<IReadOnlyList<CategoriaDto>>(), 7)
            .Returns(1);

        await sut.CambiarCategoriaSeleccionadosCommand.ExecuteAsync(null);

        await _inventario.Received(1).CambiarCategoriaAsync(
            Arg.Is<IReadOnlyCollection<int>>(ids => ids.Count == 2), 1, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarRubroSeleccionados_DialogoCancelado_NoCambiaNada()
    {
        var sut = CrearConDosSeleccionados();
        _dialogos.MostrarDialogoCambiarCategoria(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IReadOnlyList<RubroDto>>(), Arg.Any<IReadOnlyList<CategoriaDto>>(), null)
            .Returns((int?)null);

        await sut.CambiarRubroSeleccionadosCommand.ExecuteAsync(null);

        await _inventario.DidNotReceiveWithAnyArgs().CambiarCategoriaAsync(default!, default, default);
    }
}
