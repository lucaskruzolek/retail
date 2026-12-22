using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Retail.App.Services;
using Retail.App.UnitTests.Helpers;
using Retail.App.ViewModels.Comun;
using Retail.App.ViewModels.Pedidos;
using Retail.App.ViewModels.Proveedores;
using Retail.Application.DTOs.Articulos;
using Retail.Application.DTOs.Clasificacion;
using Retail.Application.DTOs.Pedidos;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

public class ImportadorCatalogosViewModelTests : IDisposable
{
    private readonly IProveedorService _proveedorService;
    private readonly IProveedorDialogService _dialogService;
    private readonly IInventarioService _inventarioService;
    private readonly IRubroService _rubroService;
    private readonly IClasificacionCatalogoService _clasificacionCatalogoService;
    private readonly INavigationService _navigationService;
    private readonly IPedidoService _pedidoService;
    private readonly IPedidoDialogService _pedidoDialogService;
    private readonly ICurrentUserSession _session;
    private static readonly TimeSpan LimiteEspera = TimeSpan.FromSeconds(5);

    // 2026-10-28 12:00 UTC = 09:00 en Argentina.
    private readonly RelojDePrueba _reloj = new(new DateTimeOffset(2026, 10, 28, 12, 0, 0, TimeSpan.Zero));

    private readonly ITerminoClasificacionService _terminoService = Substitute.For<ITerminoClasificacionService>();
    private readonly ImportadorCatalogosViewModel _sut;

    public ImportadorCatalogosViewModelTests()
    {
        _proveedorService = Substitute.For<IProveedorService>();
        _dialogService = Substitute.For<IProveedorDialogService>();
        _inventarioService = Substitute.For<IInventarioService>();
        _rubroService = Substitute.For<IRubroService>();
        _clasificacionCatalogoService = Substitute.For<IClasificacionCatalogoService>();
        _navigationService = Substitute.For<INavigationService>();
        _pedidoService = Substitute.For<IPedidoService>();
        _pedidoDialogService = Substitute.For<IPedidoDialogService>();

        // Por defecto, un Encargado en sesión: puede pedir (A-14).
        _session = Substitute.For<ICurrentUserSession>();
        _session.IdUsuario.Returns(7);
        _session.EsEncargado.Returns(true);

        // Por defecto el catálogo responde vacío. Sin esto el mock devuelve null, la carga que dispara
        // ProveedorActivo falla y su mensaje de error puede pisar el de otro comando (H-18).
        _proveedorService.ListarItemsCatalogoAsync(default!, default)
            .ReturnsForAnyArgs(new CatalogoPaginadoDto());

        // Opciones de los filtros de Categoría y Marca: un rubro con dos categorías y una marca.
        _rubroService.ListarAsync(null, Arg.Any<CancellationToken>())
            .Returns(new List<RubroDto> { new() { IdRubro = 1, NombreRubro = "Librería" } });
        _inventarioService.ListarCategoriasAsync(Arg.Any<CancellationToken>())
            .Returns(new List<CategoriaDto>
            {
                new() { IdCategoria = 10, NombreCategoria = "Cuadernos", IdRubro = 1 },
                new() { IdCategoria = 11, NombreCategoria = "Lápices", IdRubro = 1 }
            });
        _inventarioService.ListarMarcasAsync(Arg.Any<CancellationToken>())
            .Returns(new List<MarcaDto> { new() { IdMarca = 20, NombreMarca = "Rivadavia" } });

        // Por defecto no hay valores sin traducir y la clasificación sale bien.
        _clasificacionCatalogoService.ObtenerValoresSinTraducirAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new List<ValorSinTraducirDto>());
        _clasificacionCatalogoService.ClasificarAsync(Arg.Any<int>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(new ResultadoClasificacionCatalogoDto { ItemsClasificados = 3, ConCategoria = 2, ConMarca = 2, SinCategoria = 1 });

        _sut = new ImportadorCatalogosViewModel(
            _proveedorService,
            _dialogService,
            _inventarioService,
            _rubroService,
            _clasificacionCatalogoService,
            _navigationService,
            new IncorporarArticulosModalViewModel(
                Substitute.For<IClasificacionService>(),
                _terminoService,
                Substitute.For<IEquivalenciaClasificacionService>(),
                Substitute.For<IRubroService>(),
                Substitute.For<ICurrentUserSession>(),
                NullLogger<IncorporarArticulosModalViewModel>.Instance),
            new FlujoPedirArticulos(_pedidoService, _pedidoDialogService, _session, NullLogger<FlujoPedirArticulos>.Instance),
            _reloj,
            NullLogger<ImportadorCatalogosViewModel>.Instance);
    }

    public void Dispose()
    {
        _sut.Dispose();
        GC.SuppressFinalize(this);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task EditarItemCatalogoCommand_SegunSeGuarde_RecargaElCatalogo(bool guardo, int recargas)
    {
        await _sut.InicializarAsync(new ProveedorDto { IdProveedor = 1, RazonSocial = "Distribuidora Sur", Cuit = "30112233446" });
        var item = new CatalogoProveedorDto
        {
            Id = 40,
            IdProveedor = 1,
            CodigoProveedor = "COD-001",
            DescripcionProveedor = "Resma A4",
            CostoReposicion = 4500m
        };
        _dialogService.AbrirEditarItemCatalogoAsync(item).Returns(guardo);
        _proveedorService.ClearReceivedCalls();

        await _sut.EditarItemCatalogoCommand.ExecuteAsync(item);

        await _proveedorService.Received(recargas)
            .ListarItemsCatalogoAsync(Arg.Any<ConsultaCatalogoProveedorDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Inicializar_ConProveedor_FijaProveedorActivoYCargaCatalogo()
    {
        // Arrange
        var proveedor = new ProveedorDto
        {
            IdProveedor = 3,
            RazonSocial = "Distribuidora Papelera",
            Cuit = "30-33333333-3"
        };

        var paginado = new CatalogoPaginadoDto
        {
            Items = new List<CatalogoProveedorDto>
            {
                new()
                {
                    Id = 1,
                    IdProveedor = 3,
                    CodigoProveedor = "PAP-01",
                    DescripcionProveedor = "Resma A4 75g",
                    CostoReposicion = 4500m,
                    FechaActualizacion = DateTime.UtcNow
                }
            },
            TotalRegistros = 1,
            PaginaActual = 1,
            TamanoPagina = 50
        };

        _proveedorService.ListarItemsCatalogoAsync(Arg.Any<ConsultaCatalogoProveedorDto>(), Arg.Any<CancellationToken>())
            .Returns(paginado);

        // Act
        await _sut.InicializarAsync(proveedor);

        // Assert
        _sut.ProveedorActivo.Should().Be(proveedor);
        _sut.TotalItemsCatalogo.Should().Be(1);
        _sut.PaginaActual.Should().Be(1);
        _sut.TotalPaginas.Should().Be(1);
    }

    [Fact]
    public async Task VincularArticuloCommand_CuandoDialogoRetornaTrue_RecargaItems()
    {
        // Arrange
        var proveedor = new ProveedorDto { IdProveedor = 5, RazonSocial = "Proveedor 5", Cuit = "30-55555555-5" };
        var item = new CatalogoProveedorDto
        {
            Id = 12,
            IdProveedor = 5,
            CodigoProveedor = "SKU-99",
            DescripcionProveedor = "Item para vincular",
            CostoReposicion = 200m,
            FechaActualizacion = DateTime.UtcNow
        };

        _proveedorService.ListarItemsCatalogoAsync(Arg.Any<ConsultaCatalogoProveedorDto>(), Arg.Any<CancellationToken>())
            .Returns(new CatalogoPaginadoDto
            {
                Items = new List<CatalogoProveedorDto> { item },
                TotalRegistros = 1,
                PaginaActual = 1,
                TamanoPagina = 50
            });

        await _sut.InicializarAsync(proveedor);
        _dialogService.AbrirSelectorVinculacionArticuloAsync(item).Returns(true);

        // Act
        await _sut.VincularArticuloCommand.ExecuteAsync(item);

        // Assert
        await _dialogService.Received(1).AbrirSelectorVinculacionArticuloAsync(item);
        _dialogService.Received(1).MostrarAviso(
            Arg.Is<string>(m => m.Contains("vinculado con éxito")),
            TipoAvisoFlotanteEnum.Exito,
            Arg.Any<TimeSpan?>());
        _sut.TieneMensajeEstado.Should().BeFalse();
    }

    private static CatalogoProveedorDto ItemDeCatalogo(bool vinculado = false)
    {
        return new CatalogoProveedorDto
        {
            Id = 31,
            IdProveedor = 5,
            CodigoProveedor = "MAN-01",
            DescripcionProveedor = "Ítem cargado a mano",
            CostoReposicion = 150m,
            EstaVinculado = vinculado,
            EsCargaManual = true,
            FechaActualizacion = DateTime.UtcNow
        };
    }

    private async Task InicializarConProveedorCincoAsync()
    {
        await _sut.InicializarAsync(new ProveedorDto { IdProveedor = 5, RazonSocial = "Proveedor 5", Cuit = "30-55555555-5" });
        _proveedorService.ClearReceivedCalls();
    }

    [Fact]
    public async Task NuevoItemCatalogoCommand_CuandoSeGuarda_RecargaElCatalogoYNotifica()
    {
        // Arrange
        await InicializarConProveedorCincoAsync();
        _dialogService.AbrirNuevoItemCatalogoAsync(_sut.ProveedorActivo!).Returns(ItemDeCatalogo());

        // Act
        await _sut.NuevoItemCatalogoCommand.ExecuteAsync(null);

        // Assert
        await _proveedorService.ReceivedWithAnyArgs(1).ListarItemsCatalogoAsync(default!, default);
        _sut.MensajeEstado.Should().Contain("MAN-01");
    }

    [Fact]
    public async Task NuevoItemCatalogoCommand_CuandoSeCancela_NoRecargaElCatalogo()
    {
        // Arrange
        await InicializarConProveedorCincoAsync();
        _dialogService.AbrirNuevoItemCatalogoAsync(_sut.ProveedorActivo!).Returns((CatalogoProveedorDto?)null);

        // Act
        await _sut.NuevoItemCatalogoCommand.ExecuteAsync(null);

        // Assert
        await _proveedorService.DidNotReceiveWithAnyArgs().ListarItemsCatalogoAsync(default!, default);
        _sut.MensajeEstado.Should().BeNullOrEmpty();
    }

    [Fact]
    public async Task EliminarItemCatalogoCommand_SinConfirmar_NoLlamaAlServicio()
    {
        // Arrange
        await InicializarConProveedorCincoAsync();
        var item = ItemDeCatalogo();
        _dialogService.ConfirmarEliminacionItemCatalogoAsync(item).Returns(false);

        // Act
        await _sut.EliminarItemCatalogoCommand.ExecuteAsync(item);

        // Assert
        await _proveedorService.DidNotReceiveWithAnyArgs().EliminarItemCatalogoAsync(default, default);
        await _proveedorService.DidNotReceiveWithAnyArgs().ListarItemsCatalogoAsync(default!, default);
    }

    [Fact]
    public async Task EliminarItemCatalogoCommand_ConfirmadoYSinVinculo_EliminaYRecarga()
    {
        // Arrange
        await InicializarConProveedorCincoAsync();
        var item = ItemDeCatalogo();
        _dialogService.ConfirmarEliminacionItemCatalogoAsync(item).Returns(true);

        // Act
        await _sut.EliminarItemCatalogoCommand.ExecuteAsync(item);

        // Assert
        await _proveedorService.Received(1).EliminarItemCatalogoAsync(31, Arg.Any<CancellationToken>());
        await _proveedorService.ReceivedWithAnyArgs(1).ListarItemsCatalogoAsync(default!, default);
        _sut.MensajeEstado.Should().Contain("eliminado");
    }

    [Fact]
    public async Task EliminarItemCatalogoCommand_CuandoElServicioRechaza_MuestraElErrorYNoRecarga()
    {
        // Arrange
        await InicializarConProveedorCincoAsync();
        var item = ItemDeCatalogo();
        _dialogService.ConfirmarEliminacionItemCatalogoAsync(item).Returns(true);
        _proveedorService.EliminarItemCatalogoAsync(31, Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new DomainException("Desvincúlelo desde el artículo antes de eliminarlo")));

        // Act
        await _sut.EliminarItemCatalogoCommand.ExecuteAsync(item);

        // Assert
        _sut.MensajeError.Should().Contain("Desvincúlelo");
        await _proveedorService.DidNotReceiveWithAnyArgs().ListarItemsCatalogoAsync(default!, default);
    }

    [Fact]
    public void EliminarItemCatalogoCommand_ConItemVinculado_NoSePuedeEjecutar()
    {
        // Act & Assert
        _sut.EliminarItemCatalogoCommand.CanExecute(ItemDeCatalogo(vinculado: true)).Should().BeFalse();
        _sut.EliminarItemCatalogoCommand.CanExecute(ItemDeCatalogo(vinculado: false)).Should().BeTrue();
    }

    [Fact]
    public async Task IncorporarSeleccionadosCommand_SinElementosSeleccionados_EstableceMensajeDeError()
    {
        // Arrange
        var proveedor = new ProveedorDto { IdProveedor = 1, RazonSocial = "Prov 1", Cuit = "30-11111111-1" };
        _sut.ProveedorActivo = proveedor;

        // Act
        await _sut.IncorporarSeleccionadosCommand.ExecuteAsync(new List<CatalogoProveedorDto>());

        // Assert
        _sut.TieneMensajeError.Should().BeTrue();
        _sut.MensajeError.Should().Contain("Seleccione al menos un artículo");
    }

    [Fact]
    public async Task IncorporarSeleccionadosCommand_ModalConfirmado_IncorporaYRecarga()
    {
        // Arrange
        _sut.ProveedorActivo = new ProveedorDto { IdProveedor = 1, RazonSocial = "Prov 1", Cuit = "30-11111111-1" };
        var item = CrearItemSinIncorporar(40);
        _dialogService.MostrarIncorporacion(Arg.Any<IncorporarArticulosModalViewModel>()).Returns(true);
        _proveedorService.IncorporarArticulosATiendaAsync(Arg.Any<IncorporarCatalogoArticulosDto>(), Arg.Any<CancellationToken>())
            .Returns(new ResultadoIncorporacionDto { Incorporados = 1, OmitidosYaVinculados = 0 });

        // Act
        await _sut.IncorporarSeleccionadosCommand.ExecuteAsync(new List<CatalogoProveedorDto> { item });

        // Assert
        _dialogService.Received(1).MostrarIncorporacion(Arg.Is<IncorporarArticulosModalViewModel>(m => m.Items.Count == 1));
        await _proveedorService.Received(1).IncorporarArticulosATiendaAsync(
            Arg.Is<IncorporarCatalogoArticulosDto>(d => d.Items.Count == 1),
            Arg.Any<CancellationToken>());
        _dialogService.Received(1).MostrarAviso(
            "1 artículo(s) incorporados a la tienda correctamente.",
            TipoAvisoFlotanteEnum.Exito,
            Arg.Any<TimeSpan?>());
        _sut.TieneMensajeEstado.Should().BeFalse();
    }

    [Fact]
    public async Task IncorporarSeleccionadosCommand_ModalCancelado_NoIncorpora()
    {
        // Arrange
        _sut.ProveedorActivo = new ProveedorDto { IdProveedor = 1, RazonSocial = "Prov 1", Cuit = "30-11111111-1" };
        _dialogService.MostrarIncorporacion(Arg.Any<IncorporarArticulosModalViewModel>()).Returns(false);

        // Act
        await _sut.IncorporarSeleccionadosCommand.ExecuteAsync(new List<CatalogoProveedorDto> { CrearItemSinIncorporar(40) });

        // Assert
        await _proveedorService.DidNotReceiveWithAnyArgs().IncorporarArticulosATiendaAsync(default!, default);
        _sut.TieneMensajeError.Should().BeFalse();
    }

    [Fact]
    public async Task IncorporarSeleccionadosCommand_ConCargaDelCatalogoEnCurso_EsperaQueLibereElContexto()
    {
        // Arrange: la carga del catálogo ocupa el DbContext de la pantalla cuando el usuario pide incorporar.
        var consulto = new TaskCompletionSource();
        var respuesta = new TaskCompletionSource<CatalogoPaginadoDto>();
        ConfigurarRespuesta(string.Empty, respuesta.Task, consulto);
        _sut.ProveedorActivo = new ProveedorDto { IdProveedor = 1, RazonSocial = "Prov 1", Cuit = "30-11111111-1" };
        await consulto.Task.WaitAsync(LimiteEspera);

        // Las opciones de los filtros de columna también leen categorías y marcas, pero con la primera carga: acá se mide
        // solo la incorporación.
        _inventarioService.ClearReceivedCalls();

        // Act
        var incorporacion = _sut.IncorporarSeleccionadosCommand.ExecuteAsync(new List<CatalogoProveedorDto> { CrearItemSinIncorporar(40) });
        await Task.Delay(200);
        var consultoDiccionariosAntesDeLiberar = _inventarioService.ReceivedCalls().Count();
        respuesta.SetResult(Paginado("PAP-01"));
        await incorporacion.WaitAsync(LimiteEspera);

        // Assert
        consultoDiccionariosAntesDeLiberar.Should().Be(0, "mientras la carga ocupa el DbContext, la incorporación espera su turno (H-19)");
        await _inventarioService.Received(1).ListarCategoriasAsync(Arg.Any<CancellationToken>());
        _dialogService.Received(1).MostrarIncorporacion(Arg.Any<IncorporarArticulosModalViewModel>());
    }

    [Fact]
    public async Task IncorporarSeleccionadosCommand_FallaLaLecturaDeDiccionarios_InformaYNoAbreElModal()
    {
        // Arrange
        _sut.ProveedorActivo = new ProveedorDto { IdProveedor = 1, RazonSocial = "Prov 1", Cuit = "30-11111111-1" };
        _inventarioService.ListarCategoriasAsync(Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<Retail.Application.DTOs.Articulos.CategoriaDto>>(_ => throw new InvalidOperationException("SQL caído"));

        // Act
        await _sut.IncorporarSeleccionadosCommand.ExecuteAsync(new List<CatalogoProveedorDto> { CrearItemSinIncorporar(40) });

        // Assert
        _sut.MensajeError.Should().Be("Error al incorporar artículos.");
        _dialogService.DidNotReceiveWithAnyArgs().MostrarIncorporacion(default!);
    }

    [Fact]
    public async Task IncorporarSeleccionadosCommand_ServicioRechazaLaIncorporacion_MuestraElMotivo()
    {
        // Arrange
        _sut.ProveedorActivo = new ProveedorDto { IdProveedor = 1, RazonSocial = "Prov 1", Cuit = "30-11111111-1" };
        _dialogService.MostrarIncorporacion(Arg.Any<IncorporarArticulosModalViewModel>()).Returns(true);
        _proveedorService.IncorporarArticulosATiendaAsync(Arg.Any<IncorporarCatalogoArticulosDto>(), Arg.Any<CancellationToken>())
            .Returns<ResultadoIncorporacionDto>(_ => throw new DomainException("El código de barras ya existe en la tienda."));

        // Act
        await _sut.IncorporarSeleccionadosCommand.ExecuteAsync(new List<CatalogoProveedorDto> { CrearItemSinIncorporar(40) });

        // Assert
        _sut.MensajeError.Should().Be("El código de barras ya existe en la tienda.");
        _sut.TieneMensajeEstado.Should().BeFalse();
        _sut.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task IncorporarSeleccionadosCommand_ConItemsYaVinculados_AlModalSoloEntranLosSinIncorporar()
    {
        // Arrange
        _sut.ProveedorActivo = new ProveedorDto { IdProveedor = 1, RazonSocial = "Prov 1", Cuit = "30-11111111-1" };
        var yaEnTienda = CrearItemSinIncorporar(41) with { EstaVinculado = true };
        _dialogService.MostrarIncorporacion(Arg.Any<IncorporarArticulosModalViewModel>()).Returns(false);

        // Act
        await _sut.IncorporarSeleccionadosCommand.ExecuteAsync(
            new List<CatalogoProveedorDto> { CrearItemSinIncorporar(40), yaEnTienda });

        // Assert
        _dialogService.Received(1).MostrarIncorporacion(
            Arg.Is<IncorporarArticulosModalViewModel>(m => m.Items.Count == 1 && m.Items[0].IdCatalogo == 40));
    }

    [Fact]
    public async Task IncorporarSeleccionadosCommand_TodosYaVinculados_InformaYNoAbreElModal()
    {
        // Arrange
        _sut.ProveedorActivo = new ProveedorDto { IdProveedor = 1, RazonSocial = "Prov 1", Cuit = "30-11111111-1" };

        // Act
        await _sut.IncorporarSeleccionadosCommand.ExecuteAsync(
            new List<CatalogoProveedorDto> { CrearItemSinIncorporar(40) with { EstaVinculado = true } });

        // Assert
        _dialogService.DidNotReceive().MostrarIncorporacion(Arg.Any<IncorporarArticulosModalViewModel>());
        _sut.MensajeError.Should().Be("Los ítems seleccionados ya están en la tienda.");
    }

    [Fact]
    public async Task IncorporarItemCommand_ItemSinIncorporar_AbreElModalConEseItemYConfirmaConAviso()
    {
        // Arrange
        _sut.ProveedorActivo = new ProveedorDto { IdProveedor = 1, RazonSocial = "Prov 1", Cuit = "30-11111111-1" };
        _dialogService.MostrarIncorporacion(Arg.Any<IncorporarArticulosModalViewModel>()).Returns(true);
        _proveedorService.IncorporarArticulosATiendaAsync(Arg.Any<IncorporarCatalogoArticulosDto>(), Arg.Any<CancellationToken>())
            .Returns(new ResultadoIncorporacionDto { Incorporados = 1, OmitidosYaVinculados = 0 });

        // Act
        await _sut.IncorporarItemCommand.ExecuteAsync(CrearItemSinIncorporar(40));

        // Assert
        _dialogService.Received(1).MostrarIncorporacion(
            Arg.Is<IncorporarArticulosModalViewModel>(m => m.Items.Count == 1 && m.Items[0].IdCatalogo == 40));
        _dialogService.Received(1).MostrarAviso(
            "1 artículo(s) incorporados a la tienda correctamente.",
            TipoAvisoFlotanteEnum.Exito,
            Arg.Any<TimeSpan?>());
    }

    [Fact]
    public async Task IncorporarItemCommand_ItemYaEnTienda_NoAbreElModal()
    {
        // Arrange
        _sut.ProveedorActivo = new ProveedorDto { IdProveedor = 1, RazonSocial = "Prov 1", Cuit = "30-11111111-1" };

        // Act
        await _sut.IncorporarItemCommand.ExecuteAsync(CrearItemSinIncorporar(40) with { EstaVinculado = true });

        // Assert
        _dialogService.DidNotReceive().MostrarIncorporacion(Arg.Any<IncorporarArticulosModalViewModel>());
    }

    [Fact]
    public async Task IncorporarSeleccionadosCommand_ConReglasPropuestas_LasAvisaAparteComoInformacion()
    {
        // Arrange
        _sut.ProveedorActivo = new ProveedorDto { IdProveedor = 1, RazonSocial = "Prov 1", Cuit = "30-11111111-1" };
        _dialogService.MostrarIncorporacion(Arg.Any<IncorporarArticulosModalViewModel>()).Returns(true);
        _proveedorService.IncorporarArticulosATiendaAsync(Arg.Any<IncorporarCatalogoArticulosDto>(), Arg.Any<CancellationToken>())
            .Returns(new ResultadoIncorporacionDto { Incorporados = 1, OmitidosYaVinculados = 0 });
        _terminoService.ListarParesPropuestosAsync(null)
            .Returns(new List<ParPropuestoDto>
            {
                new()
                {
                    IdTermino = 1,
                    Termino = "cuaderno",
                    SegundaPalabra = "tapa",
                    IdCategoria = 10,
                    NombreCategoria = "Cuadernos",
                    Coincidencias = 3,
                    Total = 3,
                    Ejemplos = ["Cuaderno tapa dura"]
                }
            });

        // Act
        await _sut.IncorporarSeleccionadosCommand.ExecuteAsync(new List<CatalogoProveedorDto> { CrearItemSinIncorporar(40) });

        // Assert
        _dialogService.Received(1).MostrarAviso(
            Arg.Is<string>(m => m.StartsWith("Hay 1 par propuesto")),
            TipoAvisoFlotanteEnum.Informacion,
            Arg.Any<TimeSpan?>());
    }

    [Fact]
    public void TextoIncorporar_SeleccionMixta_CuentaSoloLosQueNoEstanEnTienda()
    {
        // Arrange
        _sut.ItemsCatalogo.Add(CrearItemSinIncorporar(40) with { EstaSeleccionado = true });
        _sut.ItemsCatalogo.Add(CrearItemSinIncorporar(41) with { EstaSeleccionado = true, EstaVinculado = true });
        _sut.ItemsCatalogo.Add(CrearItemSinIncorporar(42));

        // Act & Assert
        _sut.CantidadSeleccionados.Should().Be(2);
        _sut.CantidadIncorporables.Should().Be(1);
        _sut.PuedeIncorporar.Should().BeTrue();
        _sut.TextoIncorporar.Should().Be("Incorporar a tienda (1)");
    }

    [Fact]
    public void TooltipIncorporar_SoloSeleccionadosYaEnTienda_ExplicaPorQueEstaDeshabilitado()
    {
        // Arrange
        _sut.ItemsCatalogo.Add(CrearItemSinIncorporar(41) with { EstaSeleccionado = true, EstaVinculado = true });

        // Act & Assert
        _sut.PuedeIncorporar.Should().BeFalse();
        _sut.TextoIncorporar.Should().Be("Incorporar a tienda");
        _sut.TooltipIncorporar.Should().Be("Los ítems seleccionados ya están en la tienda");
    }

    private static CatalogoProveedorDto CrearItemSinIncorporar(int id)
    {
        return new CatalogoProveedorDto
        {
            Id = id,
            IdProveedor = 1,
            CodigoProveedor = $"SKU-{id}",
            DescripcionProveedor = $"Ítem {id}",
            CostoReposicion = 100m,
            FechaActualizacion = DateTime.UtcNow
        };
    }

    [Fact]
    public async Task CargarProveedoresDisponibles_DebePoblarColeccionYSeleccionarPrimerProveedor()
    {
        // Arrange
        var lista = new List<ProveedorDto>
        {
            new() { IdProveedor = 1, RazonSocial = "Distribuidora A", Cuit = "30-11111111-1" },
            new() { IdProveedor = 2, RazonSocial = "Distribuidora B", Cuit = "30-22222222-2" }
        };

        _proveedorService.ListarProveedoresAsync(Arg.Any<CancellationToken>())
            .Returns(lista);

        // Act
        await _sut.CargarProveedoresDisponiblesAsync();

        // Assert
        _sut.ProveedoresDisponibles.Should().HaveCount(2);
        _sut.ProveedorActivo.Should().NotBeNull();
        _sut.ProveedorActivo!.IdProveedor.Should().Be(1);
    }

    [Fact]
    public async Task ImportarPlanillaCommand_CuandoDialogoRetornaResultado_ActualizaResultadoYRecargaCatalogo()
    {
        // Arrange
        var proveedor = new ProveedorDto { IdProveedor = 7, RazonSocial = "Distribuidora Mayorista", Cuit = "30-77777777-7" };
        _sut.ProveedorActivo = proveedor;

        var resultadoDto = new ResultadoImportacionDto
        {
            TotalFilasProcesadas = 100,
            NuevosRegistros = 80,
            PreciosActualizados = 15,
            FilasConError = 5,
            TiempoTranscurrido = TimeSpan.FromSeconds(2)
        };

        _dialogService.AbrirImportarPlanillaAsync(proveedor).Returns(resultadoDto);
        _proveedorService.ListarItemsCatalogoAsync(Arg.Any<ConsultaCatalogoProveedorDto>(), Arg.Any<CancellationToken>())
            .Returns(new CatalogoPaginadoDto { Items = new List<CatalogoProveedorDto>(), TotalRegistros = 0, PaginaActual = 1, TamanoPagina = 50 });

        // Act
        await _sut.ImportarPlanillaCommand.ExecuteAsync(null);

        // Assert
        await _dialogService.Received(1).AbrirImportarPlanillaAsync(proveedor);
        _sut.UltimoResultado.Should().Be(resultadoDto);
        _sut.MensajeEstado.Should().Contain("Importación completada");
    }

    [Fact]
    public async Task FiltroEstado_CuandoCambia_ReiniciaPaginaYRecargaCatalogo()
    {
        // Arrange
        var proveedor = new ProveedorDto { IdProveedor = 8, RazonSocial = "Distribuidora Test", Cuit = "30-88888888-8" };
        await _sut.InicializarAsync(proveedor);
        _sut.PaginaActual = 3;

        // Act
        _sut.FiltroEstado = EstadoVinculacionCatalogoEnum.YaEnTienda;
        await Task.Delay(50);

        // Assert
        _sut.PaginaActual.Should().Be(1);
        await _proveedorService.Received().ListarItemsCatalogoAsync(
            Arg.Is<ConsultaCatalogoProveedorDto>(c => c.EstadoVinculacion == EstadoVinculacionCatalogoEnum.YaEnTienda),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(EstadoVinculacionCatalogoEnum.SinIncorporar)]
    [InlineData(EstadoVinculacionCatalogoEnum.YaEnTienda)]
    public async Task FiltroEstadoVinculacion_ConUnaOpcionAplicada_FijaEseEstadoYConsultaConEl(EstadoVinculacionCatalogoEnum estado)
    {
        // Arrange
        var proveedor = new ProveedorDto { IdProveedor = 8, RazonSocial = "Distribuidora Test", Cuit = "30-88888888-8" };
        await _sut.InicializarAsync(proveedor);

        // Act
        AplicarFiltroEstado((int)estado);
        await Task.Delay(50);

        // Assert
        _sut.FiltroEstado.Should().Be(estado);
        _sut.PaginaActual.Should().Be(1);
        await _proveedorService.Received().ListarItemsCatalogoAsync(
            Arg.Is<ConsultaCatalogoProveedorDto>(c => c.EstadoVinculacion == estado),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FiltroEstadoVinculacion_ConNingunaOpcionAplicada_VuelveATodos()
    {
        // Arrange
        var proveedor = new ProveedorDto { IdProveedor = 8, RazonSocial = "Distribuidora Test", Cuit = "30-88888888-8" };
        await _sut.InicializarAsync(proveedor);
        AplicarFiltroEstado((int)EstadoVinculacionCatalogoEnum.YaEnTienda);

        // Act
        AplicarFiltroEstado();

        // Assert
        _sut.FiltroEstado.Should().Be(EstadoVinculacionCatalogoEnum.Todos);
    }

    [Fact]
    public async Task FiltroEstadoVinculacion_ConAmbasOpcionesAplicadas_VuelveATodos()
    {
        // Arrange
        var proveedor = new ProveedorDto { IdProveedor = 8, RazonSocial = "Distribuidora Test", Cuit = "30-88888888-8" };
        await _sut.InicializarAsync(proveedor);
        AplicarFiltroEstado((int)EstadoVinculacionCatalogoEnum.SinIncorporar);

        // Act
        AplicarFiltroEstado((int)EstadoVinculacionCatalogoEnum.SinIncorporar, (int)EstadoVinculacionCatalogoEnum.YaEnTienda);

        // Assert
        _sut.FiltroEstado.Should().Be(EstadoVinculacionCatalogoEnum.Todos);
    }

    [Fact]
    public async Task LimpiarFiltrosCommand_ConBusquedaYEstado_QuitaAmbosFiltros()
    {
        // Arrange
        var proveedor = new ProveedorDto { IdProveedor = 8, RazonSocial = "Distribuidora Test", Cuit = "30-88888888-8" };
        await _sut.InicializarAsync(proveedor);
        _sut.TextoBusquedaCatalogo = "resma";
        AplicarFiltroEstado((int)EstadoVinculacionCatalogoEnum.SinIncorporar);

        // Act
        _sut.LimpiarFiltrosCommand.Execute(null);

        // Assert
        _sut.TextoBusquedaCatalogo.Should().BeEmpty();
        _sut.FiltroEstado.Should().Be(EstadoVinculacionCatalogoEnum.Todos);
        _sut.FiltroEstadoVinculacion.HayFiltroActivo.Should().BeFalse();
        _sut.LimpiarFiltrosCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task LimpiarFiltrosCommand_ConFiltrosDeCategoriaYMarca_LosVaciaYRecarga()
    {
        // Arrange
        var proveedor = new ProveedorDto { IdProveedor = 8, RazonSocial = "Distribuidora Test", Cuit = "30-88888888-8" };
        await _sut.InicializarAsync(proveedor);
        AplicarFiltro(_sut.FiltroCategoria, 10);
        AplicarFiltro(_sut.FiltroMarca, ConsultaCatalogoProveedorDto.IdSinMarca);
        _proveedorService.ClearReceivedCalls();

        // Act
        _sut.LimpiarFiltrosCommand.Execute(null);
        await Task.Delay(50);

        // Assert
        _sut.FiltroCategoria.HayFiltroActivo.Should().BeFalse();
        _sut.FiltroMarca.HayFiltroActivo.Should().BeFalse();
        _sut.HayFiltrosActivos.Should().BeFalse();
        await _proveedorService.Received().ListarItemsCatalogoAsync(
            Arg.Is<ConsultaCatalogoProveedorDto>(c => c.IdsCategoria.Count == 0 && c.IdsMarca.Count == 0),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task InicializarAsync_CargaLasOpcionesDeCategoriaYMarcaConLosCentinelas()
    {
        // Act
        await _sut.InicializarAsync(new ProveedorDto { IdProveedor = 8, RazonSocial = "Distribuidora Test", Cuit = "30-88888888-8" });

        // Assert
        var categorias = _sut.FiltroCategoria.Grupos.SelectMany(g => g.Opciones).ToList();
        categorias.Select(o => o.Id).Should().Equal(ConsultaCatalogoProveedorDto.IdSinCategoria, 10, 11);
        _sut.FiltroMarca.Grupos.SelectMany(g => g.Opciones).Select(o => o.Id)
            .Should().Equal(ConsultaCatalogoProveedorDto.IdSinMarca, 20);
    }

    [Fact]
    public async Task InicializarAsync_AlAsignarElProveedor_ConsultaElCatalogoUnaSolaVez()
    {
        // Arrange: la pausa al avisar el cambio de proveedor deja que una carga lanzada desde el setter llegue a la base
        // antes de que otra la cancele. Sin ella, que se consulte una o dos veces depende de la velocidad de la máquina.
        _sut.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(_sut.ProveedorActivo))
            {
                Thread.Sleep(200);
            }
        };

        // Act
        await _sut.InicializarAsync(new ProveedorDto { IdProveedor = 8, RazonSocial = "Distribuidora Test", Cuit = "30-88888888-8" });

        // Assert
        await _inventarioService.Received(1).ListarCategoriasAsync(Arg.Any<CancellationToken>());
        await _proveedorService.Received(1).ListarItemsCatalogoAsync(Arg.Any<ConsultaCatalogoProveedorDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CargarCatalogoAsync_CambiandoDePagina_NoVuelveACargarLasOpcionesDeFiltro()
    {
        // Arrange
        await _sut.InicializarAsync(new ProveedorDto { IdProveedor = 8, RazonSocial = "Distribuidora Test", Cuit = "30-88888888-8" });

        // Act
        _sut.PaginaActual = 2;
        await _sut.CargarCatalogoAsync();

        // Assert
        await _inventarioService.Received(1).ListarCategoriasAsync(Arg.Any<CancellationToken>());
        await _inventarioService.Received(1).ListarMarcasAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FiltroCategoria_ConCategoriaYSinCategoria_ConsultaConAmbosIds()
    {
        // Arrange
        await _sut.InicializarAsync(new ProveedorDto { IdProveedor = 8, RazonSocial = "Distribuidora Test", Cuit = "30-88888888-8" });
        _sut.PaginaActual = 3;

        // Act
        AplicarFiltro(_sut.FiltroCategoria, 10, ConsultaCatalogoProveedorDto.IdSinCategoria);
        await Task.Delay(50);

        // Assert
        _sut.PaginaActual.Should().Be(1);
        _sut.HayFiltrosActivos.Should().BeTrue();
        await _proveedorService.Received().ListarItemsCatalogoAsync(
            Arg.Is<ConsultaCatalogoProveedorDto>(c =>
                c.IdsCategoria.Contains(10) && c.IdsCategoria.Contains(ConsultaCatalogoProveedorDto.IdSinCategoria) && c.IdsMarca.Count == 0),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FiltroMarca_ConSinMarca_ConsultaConElCentinela()
    {
        // Arrange
        await _sut.InicializarAsync(new ProveedorDto { IdProveedor = 8, RazonSocial = "Distribuidora Test", Cuit = "30-88888888-8" });

        // Act
        AplicarFiltro(_sut.FiltroMarca, ConsultaCatalogoProveedorDto.IdSinMarca);
        await Task.Delay(50);

        // Assert
        await _proveedorService.Received().ListarItemsCatalogoAsync(
            Arg.Is<ConsultaCatalogoProveedorDto>(c => c.IdsMarca.SequenceEqual(new[] { ConsultaCatalogoProveedorDto.IdSinMarca })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ImportarPlanillaCommand_ConClasificaCatalogo_ClasificaSoloLosPendientes()
    {
        // Arrange
        var proveedor = new ProveedorDto { IdProveedor = 7, RazonSocial = "Distribuidora Mayorista", Cuit = "30-77777777-7" };
        _sut.ProveedorActivo = proveedor;
        _dialogService.AbrirImportarPlanillaAsync(proveedor).Returns(ResultadoImportacion(clasifica: true));

        // Act
        await _sut.ImportarPlanillaCommand.ExecuteAsync(null);

        // Assert
        await _clasificacionCatalogoService.Received(1).ClasificarAsync(7, true, Arg.Any<CancellationToken>());
        _sut.MensajeEstado.Should().StartWith("Importación completada")
            .And.EndWith("Se clasificaron 3 ítems nuevos o modificados: 2 con categoría y 2 con marca. 1 quedó sin categoría.");
        _sut.MostrarVerSinCategoria.Should().BeTrue();
    }

    [Fact]
    public async Task ImportarPlanillaCommand_SinClasificaCatalogo_NoClasifica()
    {
        // Arrange
        var proveedor = new ProveedorDto { IdProveedor = 7, RazonSocial = "Distribuidora Mayorista", Cuit = "30-77777777-7" };
        _sut.ProveedorActivo = proveedor;
        _dialogService.AbrirImportarPlanillaAsync(proveedor).Returns(ResultadoImportacion(clasifica: false));

        // Act
        await _sut.ImportarPlanillaCommand.ExecuteAsync(null);

        // Assert
        await _clasificacionCatalogoService.DidNotReceiveWithAnyArgs().ObtenerValoresSinTraducirAsync(default, default);
        await _clasificacionCatalogoService.DidNotReceiveWithAnyArgs().ClasificarAsync(default, default, default);
    }

    [Fact]
    public async Task ImportarPlanillaCommand_ConValoresSinTraducir_AbreElDialogoYClasificaSiContinua()
    {
        // Arrange
        var proveedor = new ProveedorDto { IdProveedor = 7, RazonSocial = "Distribuidora Mayorista", Cuit = "30-77777777-7" };
        _sut.ProveedorActivo = proveedor;
        var valores = new List<ValorSinTraducirDto>
        {
            new() { Tipo = TipoEquivalenciaEnum.Marca, Texto = "FILGO", CantidadDeItems = 4 }
        };
        _clasificacionCatalogoService.ObtenerValoresSinTraducirAsync(7, Arg.Any<CancellationToken>()).Returns(valores);
        _dialogService.AbrirAsociarValoresCatalogoAsync(proveedor, Arg.Any<IReadOnlyList<ValorSinTraducirDto>>()).Returns(true);
        _dialogService.AbrirImportarPlanillaAsync(proveedor).Returns(ResultadoImportacion(clasifica: true));

        // Act
        await _sut.ImportarPlanillaCommand.ExecuteAsync(null);

        // Assert
        await _dialogService.Received(1).AbrirAsociarValoresCatalogoAsync(proveedor, valores);
        await _clasificacionCatalogoService.Received(1).ClasificarAsync(7, true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ClasificarCatalogoTodoCommand_DialogoCancelado_NoClasifica()
    {
        // Arrange (M-80): cancelar el diálogo aborta la clasificación.
        var proveedor = new ProveedorDto { IdProveedor = 7, RazonSocial = "Distribuidora Mayorista", Cuit = "30-77777777-7" };
        _sut.ProveedorActivo = proveedor;
        _clasificacionCatalogoService.ObtenerValoresSinTraducirAsync(7, Arg.Any<CancellationToken>())
            .Returns(new List<ValorSinTraducirDto> { new() { Tipo = TipoEquivalenciaEnum.Marca, Texto = "FILGO", CantidadDeItems = 4 } });
        _dialogService.AbrirAsociarValoresCatalogoAsync(proveedor, Arg.Any<IReadOnlyList<ValorSinTraducirDto>>()).Returns(false);

        // Act
        await _sut.ClasificarCatalogoTodoCommand.ExecuteAsync(null);

        // Assert
        await _clasificacionCatalogoService.DidNotReceiveWithAnyArgs().ClasificarAsync(default, default, default);
        _sut.MensajeEstado.Should().Be("La clasificación se canceló: los ítems siguen pendientes.");
        _sut.MostrarVerSinCategoria.Should().BeFalse();
        _sut.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task ClasificarCatalogoTodoCommand_SinValoresSinTraducir_ClasificaTodoSinAbrirElDialogo()
    {
        // Arrange
        var proveedor = new ProveedorDto { IdProveedor = 7, RazonSocial = "Distribuidora Mayorista", Cuit = "30-77777777-7" };
        _sut.ProveedorActivo = proveedor;

        // Act
        await _sut.ClasificarCatalogoTodoCommand.ExecuteAsync(null);

        // Assert
        await _dialogService.DidNotReceiveWithAnyArgs().AbrirAsociarValoresCatalogoAsync(default!, default!);
        await _clasificacionCatalogoService.Received(1).ClasificarAsync(7, false, Arg.Any<CancellationToken>());
        _sut.MensajeEstado.Should().Be("Catálogo clasificado: 3 ítems, 2 con categoría y 2 con marca. 1 quedó sin categoría.");
        _sut.MostrarVerSinCategoria.Should().BeTrue();
        _sut.MensajeError.Should().BeNull();
    }

    [Fact]
    public async Task ClasificarCatalogoTodoCommand_ElServicioRechazaLaClasificacion_MuestraElMotivo()
    {
        // Arrange
        var proveedor = new ProveedorDto { IdProveedor = 7, RazonSocial = "Distribuidora Mayorista", Cuit = "30-77777777-7" };
        _sut.ProveedorActivo = proveedor;
        _clasificacionCatalogoService.ClasificarAsync(7, false, Arg.Any<CancellationToken>())
            .Returns<ResultadoClasificacionCatalogoDto>(_ => throw new DomainException("El proveedor no existe."));

        // Act
        await _sut.ClasificarCatalogoTodoCommand.ExecuteAsync(null);

        // Assert
        _sut.MensajeError.Should().Be("El proveedor no existe.");
        _sut.TieneMensajeEstado.Should().BeFalse();
    }

    [Fact]
    public async Task ClasificarCatalogoTodoCommand_TodosConCategoria_NoMuestraElEnlace()
    {
        // Arrange
        _sut.ProveedorActivo = new ProveedorDto { IdProveedor = 7, RazonSocial = "Distribuidora Mayorista", Cuit = "30-77777777-7" };
        _clasificacionCatalogoService.ClasificarAsync(7, false, Arg.Any<CancellationToken>())
            .Returns(new ResultadoClasificacionCatalogoDto { ItemsClasificados = 1, ConCategoria = 1, ConMarca = 0, SinCategoria = 0 });

        // Act
        await _sut.ClasificarCatalogoTodoCommand.ExecuteAsync(null);

        // Assert
        _sut.MensajeEstado.Should().Be("Catálogo clasificado: 1 ítem, 1 con categoría y 0 con marca.");
        _sut.MostrarVerSinCategoria.Should().BeFalse();
    }

    [Fact]
    public async Task ImportarPlanillaCommand_SinItemsPendientes_InformaQueNoHabiaNadaQueClasificar()
    {
        // Arrange
        var proveedor = new ProveedorDto { IdProveedor = 7, RazonSocial = "Distribuidora Mayorista", Cuit = "30-77777777-7" };
        _sut.ProveedorActivo = proveedor;
        _dialogService.AbrirImportarPlanillaAsync(proveedor).Returns(ResultadoImportacion(clasifica: true));
        _clasificacionCatalogoService.ClasificarAsync(7, true, Arg.Any<CancellationToken>())
            .Returns(new ResultadoClasificacionCatalogoDto { ItemsClasificados = 0, ConCategoria = 0, ConMarca = 0, SinCategoria = 0 });

        // Act
        await _sut.ImportarPlanillaCommand.ExecuteAsync(null);

        // Assert
        _sut.MensajeEstado.Should().EndWith("No había ítems nuevos o modificados para clasificar.");
        _sut.MostrarVerSinCategoria.Should().BeFalse();
    }

    [Fact]
    public async Task VerSinCategoriaCommand_TrasClasificar_FiltraPorElCentinelaYOcultaElEnlace()
    {
        // Arrange (M-81): con la preferencia ya activa, clasificar no relee la lista de proveedores.
        await _sut.InicializarAsync(new ProveedorDto { IdProveedor = 7, RazonSocial = "Distribuidora Mayorista", Cuit = "30-77777777-7", ClasificaCatalogo = true });
        await _sut.ClasificarCatalogoTodoCommand.ExecuteAsync(null);
        _proveedorService.ClearReceivedCalls();

        // Act
        _sut.VerSinCategoriaCommand.Execute(null);
        await Task.Delay(50);

        // Assert
        _sut.FiltroCategoria.IdsAplicados.Should().Equal(ConsultaCatalogoProveedorDto.IdSinCategoria);
        _sut.MostrarVerSinCategoria.Should().BeFalse();
        _sut.HayFiltrosActivos.Should().BeTrue();
        await _proveedorService.Received().ListarItemsCatalogoAsync(
            Arg.Is<ConsultaCatalogoProveedorDto>(c => c.IdsCategoria.SequenceEqual(new[] { ConsultaCatalogoProveedorDto.IdSinCategoria })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MensajeEstado_AlCambiarTrasClasificar_OcultaElEnlace()
    {
        // Arrange: el enlace no acompaña al aviso de otra operación.
        _sut.ProveedorActivo = new ProveedorDto { IdProveedor = 7, RazonSocial = "Distribuidora Mayorista", Cuit = "30-77777777-7" };
        await _sut.ClasificarCatalogoTodoCommand.ExecuteAsync(null);

        // Act
        _sut.MensajeEstado = "Artículo vinculado con éxito al código A-1.";

        // Assert
        _sut.MostrarVerSinCategoria.Should().BeFalse();
    }

    [Fact]
    public void ClasificarCatalogoTodoCommand_SinProveedorActivo_NoPuedeEjecutarse()
    {
        _sut.ClasificarCatalogoTodoCommand.CanExecute(null).Should().BeFalse();
    }

    private static ResultadoImportacionDto ResultadoImportacion(bool clasifica)
    {
        return new ResultadoImportacionDto
        {
            TotalFilasProcesadas = 10,
            NuevosRegistros = 8,
            PreciosActualizados = 2,
            FilasConError = 0,
            TiempoTranscurrido = TimeSpan.FromSeconds(1),
            ClasificaCatalogo = clasifica
        };
    }

    /// <summary>Marca solo las opciones indicadas en un filtro de columna y pulsa "Aplicar".</summary>
    private static void AplicarFiltro(FiltroColumnaViewModel filtro, params int[] ids)
    {
        filtro.EstaAbierto = true;
        foreach (var opcion in filtro.Grupos.SelectMany(g => g.Opciones))
        {
            opcion.Seleccionada = ids.Contains(opcion.Id);
        }

        filtro.AplicarCommand.Execute(null);
    }

    /// <summary>Marca solo las opciones indicadas en el filtro de la columna Estado y pulsa "Aplicar".</summary>
    private void AplicarFiltroEstado(params int[] ids)
    {
        _sut.FiltroEstadoVinculacion.EstaAbierto = true;
        foreach (var opcion in _sut.FiltroEstadoVinculacion.Grupos.SelectMany(g => g.Opciones))
        {
            opcion.Seleccionada = ids.Contains(opcion.Id);
        }

        _sut.FiltroEstadoVinculacion.AplicarCommand.Execute(null);
    }

    [Fact]
    public async Task CargarCatalogoAsync_ConCargaReemplazadaQueRespondeTarde_EsperaQueLibereElContextoYMuestraSoloLaUltima()
    {
        // Arrange: la carga de "bi" ya está consultando cuando el usuario escribe "bic"
        var consultoBi = new TaskCompletionSource();
        var respuestaBi = new TaskCompletionSource<CatalogoPaginadoDto>();
        ConfigurarRespuesta("bi", respuestaBi.Task, consultoBi);
        ConfigurarRespuesta("bic", Task.FromResult(Paginado("BIC-01")));
        _sut.TextoBusquedaCatalogo = "bi";
        _sut.ProveedorActivo = new ProveedorDto { IdProveedor = 1, RazonSocial = "Prov 1", Cuit = "30-11111111-1" };
        await consultoBi.Task.WaitAsync(LimiteEspera);

        // Act
        _sut.TextoBusquedaCatalogo = "bic";
        await Task.Delay(400);
        var consultoBicAntesDeLiberar = ConsultasDe("bic");
        respuestaBi.SetResult(Paginado("BI-99"));
        await _sut.CargarCatalogoAsync().WaitAsync(LimiteEspera);

        // Assert
        consultoBicAntesDeLiberar.Should().Be(0, "mientras la carga anterior ocupa el DbContext, la nueva espera (H-19)");
        _sut.ItemsCatalogo.Should().ContainSingle().Which.CodigoProveedor.Should().Be("BIC-01", "la respuesta tardía de \"bi\" se descarta (H-18)");
        _sut.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task CargarCatalogoAsync_ConCargaObsoletaQueFalla_NoMuestraError()
    {
        // Arrange
        var consultoBi = new TaskCompletionSource();
        var respuestaBi = new TaskCompletionSource<CatalogoPaginadoDto>();
        ConfigurarRespuesta("bi", respuestaBi.Task, consultoBi);
        ConfigurarRespuesta("bic", Task.FromResult(Paginado("BIC-01")));
        _sut.TextoBusquedaCatalogo = "bi";
        _sut.ProveedorActivo = new ProveedorDto { IdProveedor = 1, RazonSocial = "Prov 1", Cuit = "30-11111111-1" };
        await consultoBi.Task.WaitAsync(LimiteEspera);

        // Act: la consulta reemplazada termina como termina una consulta cancelada de SQL Server
        _sut.TextoBusquedaCatalogo = "bic";
        respuestaBi.SetException(new InvalidOperationException("Operation cancelled by user"));
        await _sut.CargarCatalogoAsync().WaitAsync(LimiteEspera);

        // Assert
        _sut.MensajeError.Should().BeNull();
        _sut.ItemsCatalogo.Should().ContainSingle().Which.CodigoProveedor.Should().Be("BIC-01");
    }

    [Fact]
    public async Task Dispose_ConCargaEnCurso_NoMuestraErrorNiResultado()
    {
        // Arrange
        var consultoBi = new TaskCompletionSource();
        var respuestaBi = new TaskCompletionSource<CatalogoPaginadoDto>();
        ConfigurarRespuesta("bi", respuestaBi.Task, consultoBi);
        _sut.TextoBusquedaCatalogo = "bi";
        _sut.ProveedorActivo = new ProveedorDto { IdProveedor = 1, RazonSocial = "Prov 1", Cuit = "30-11111111-1" };
        await consultoBi.Task.WaitAsync(LimiteEspera);

        // Act: se sale de la pantalla y la consulta termina con el DbContext ya descartado
        _sut.Dispose();
        respuestaBi.SetException(new ObjectDisposedException("RetailDbContext"));
        await Task.Delay(100);

        // Assert
        _sut.MensajeError.Should().BeNull("no debe aparecer un error de una pantalla que ya no está");
        _sut.ItemsCatalogo.Should().BeEmpty();
    }

    private void ConfigurarRespuesta(string terminoBusqueda, Task<CatalogoPaginadoDto> respuesta, TaskCompletionSource? alConsultar = null)
    {
        _proveedorService.ListarItemsCatalogoAsync(
                Arg.Is<ConsultaCatalogoProveedorDto>(c => c.TerminoBusqueda == terminoBusqueda),
                Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                alConsultar?.TrySetResult();
                return respuesta;
            });
    }

    private int ConsultasDe(string terminoBusqueda)
    {
        return _proveedorService.ReceivedCalls()
            .Count(c => c.GetMethodInfo().Name == nameof(IProveedorService.ListarItemsCatalogoAsync)
                        && c.GetArguments()[0] is ConsultaCatalogoProveedorDto consulta
                        && consulta.TerminoBusqueda == terminoBusqueda);
    }
    private static CatalogoPaginadoDto Paginado(string codigo)
    {
        return new CatalogoPaginadoDto
        {
            Items = new List<CatalogoProveedorDto>
            {
                new()
                {
                    Id = 1,
                    IdProveedor = 1,
                    CodigoProveedor = codigo,
                    DescripcionProveedor = $"Artículo {codigo}",
                    CostoReposicion = 100m,
                    FechaActualizacion = DateTime.UtcNow
                }
            },
            TotalRegistros = 1,
            PaginaActual = 1,
            TamanoPagina = 50
        };
    }

    private async Task InicializarConUltimaPlanillaAsync(DateTime? fechaUtc)
    {
        _proveedorService.ListarItemsCatalogoAsync(Arg.Any<ConsultaCatalogoProveedorDto>(), Arg.Any<CancellationToken>())
            .Returns(new CatalogoPaginadoDto { FechaUltimaPlanilla = fechaUtc });

        await _sut.InicializarAsync(new ProveedorDto { IdProveedor = 3, RazonSocial = "Distribuidora Papelera", Cuit = "30-33333333-3" });
    }

    [Theory]
    [InlineData(11, "Última planilla: 28/10/2026 (hoy)")]
    [InlineData(2, "Última planilla: 27/10/2026 (hace 1 día)")] // 02:00 UTC son las 23:00 del día anterior en Argentina
    public async Task InicializarAsync_PlanillaReciente_MuestraFechaLocalYAntiguedadSinAviso(int horaUtc, string esperado)
    {
        await InicializarConUltimaPlanillaAsync(new DateTime(2026, 10, 28, horaUtc, 0, 0, DateTimeKind.Utc));

        _sut.TextoUltimaPlanilla.Should().Be(esperado);
        _sut.ListaDesactualizada.Should().BeFalse();
    }

    [Theory]
    [InlineData(28, false)] // 30 días: todavía en el límite
    [InlineData(27, true)]  // 31 días: desactualizada
    public async Task InicializarAsync_PlanillaVieja_AvisaSoloSiSuperaElUmbral(int diaSeptiembre, bool desactualizada)
    {
        await InicializarConUltimaPlanillaAsync(new DateTime(2026, 9, diaSeptiembre, 15, 0, 0, DateTimeKind.Utc));

        _sut.ListaDesactualizada.Should().Be(desactualizada);
        _sut.TextoUltimaPlanilla.Should().EndWith(desactualizada ? "(hace 31 días)" : "(hace 30 días)");
    }

    [Fact]
    public async Task InicializarAsync_ProveedorSinCatalogo_InformaQueNoHayPlanillas()
    {
        await InicializarConUltimaPlanillaAsync(null);

        _sut.FechaUltimaPlanilla.Should().BeNull();
        _sut.TextoUltimaPlanilla.Should().Be("Todavía no se importó ninguna planilla de este proveedor");
        _sut.ListaDesactualizada.Should().BeFalse();
    }

    // ------------------------------------------------------------------ //
    // Pedir al proveedor (Track 4.3, L2a-2)                              //
    // ------------------------------------------------------------------ //

    private static readonly ProveedorDto ProveedorPedidos = new() { IdProveedor = 1, RazonSocial = "Prov 1", Cuit = "30-11111111-1" };

    private async Task<(CatalogoProveedorDto Vinculado, CatalogoProveedorDto SinIncorporar)> CargarCatalogoParaPedirAsync()
    {
        var vinculado = CrearItemSinIncorporar(50) with { EstaVinculado = true, IdArticuloVinculado = 500 };
        var sinIncorporar = CrearItemSinIncorporar(51);
        _proveedorService.ListarItemsCatalogoAsync(Arg.Any<ConsultaCatalogoProveedorDto>(), Arg.Any<CancellationToken>())
            .Returns(new CatalogoPaginadoDto { Items = [vinculado, sinIncorporar], TotalRegistros = 2, PaginaActual = 1, TamanoPagina = 50 });

        await _sut.InicializarAsync(ProveedorPedidos);
        return (_sut.ItemsCatalogo[0], _sut.ItemsCatalogo[1]);
    }

    private void ConfigurarVistaPrevia(params int[] idsSinIncorporar)
    {
        _pedidoService.ObtenerVistaPreviaAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new VistaPreviaPedidoDto
            {
                Omitidos = idsSinIncorporar
                    .Select(id => new RenglonOmitidoDto { IdCatalogoProveedor = id, Motivo = MotivoOmisionPedidoEnum.SinIncorporar })
                    .ToList()
            });
    }

    private void ConfigurarGuardado()
    {
        _pedidoService.AgregarVariosAlPedidoAsync(Arg.Any<AgregarVariosAlPedidoDto>(), Arg.Any<CancellationToken>())
            .Returns(new ResultadoAgregarAlPedidoDto
            {
                Pedidos = [new PedidoResumenDto { IdPedido = 12, IdProveedor = 1, RazonSocialProveedor = "Prov 1" }]
            });
    }

    private static RespuestaPedirArticulos Confirmada(params int[] idsCatalogo)
    {
        return RespuestaPedirArticulos.Confirmada(
            idsCatalogo.Select(id => new RenglonAAgregarDto { IdCatalogoProveedor = id, Cantidad = 3 }).ToList());
    }

    [Fact]
    public async Task PedirItemCommand_ItemVinculado_GuardaElLoteConElUsuarioEnSesion()
    {
        // Arrange
        var (vinculado, _) = await CargarCatalogoParaPedirAsync();
        ConfigurarVistaPrevia();
        ConfigurarGuardado();
        _pedidoDialogService.MostrarPedirArticulos(default!, default!, default).ReturnsForAnyArgs(Confirmada(50));

        // Act
        await _sut.PedirItemCommand.ExecuteAsync(vinculado);

        // Assert
        await _pedidoService.Received(1).ObtenerVistaPreviaAsync(
            Arg.Is<IReadOnlyCollection<int>>(ids => ids.Single() == 50),
            Arg.Any<int?>(), Arg.Any<CancellationToken>());
        await _pedidoService.Received(1).AgregarVariosAlPedidoAsync(
            Arg.Is<AgregarVariosAlPedidoDto>(d => d.IdUsuario == 7 && d.Renglones.Single().IdCatalogoProveedor == 50 && d.Renglones.Single().Cantidad == 3),
            Arg.Any<CancellationToken>());
        _sut.MensajeEstado.Should().Be("Se agregó al borrador #12 (Prov 1).");
        _sut.TieneMensajeError.Should().BeFalse();
    }

    [Fact]
    public async Task PedirSeleccionadosCommand_NoVinculado_IncorporaYVuelveAPedirSinLaOferta()
    {
        // Arrange
        var (vinculado, sinIncorporar) = await CargarCatalogoParaPedirAsync();
        vinculado.EstaSeleccionado = true;
        sinIncorporar.EstaSeleccionado = true;
        ConfigurarVistaPrevia(51);
        ConfigurarGuardado();
        _pedidoDialogService.MostrarPedirArticulos(Arg.Any<VistaPreviaPedidoDto>(), Arg.Any<IReadOnlyList<string>>(), true)
            .Returns(RespuestaPedirArticulos.IncorporarPrimero);
        _pedidoDialogService.MostrarPedirArticulos(Arg.Any<VistaPreviaPedidoDto>(), Arg.Any<IReadOnlyList<string>>(), false)
            .Returns(Confirmada(50, 51));
        _dialogService.MostrarIncorporacion(Arg.Any<IncorporarArticulosModalViewModel>()).Returns(true);
        _proveedorService.IncorporarArticulosATiendaAsync(Arg.Any<IncorporarCatalogoArticulosDto>(), Arg.Any<CancellationToken>())
            .Returns(new ResultadoIncorporacionDto { Incorporados = 1, OmitidosYaVinculados = 0 });

        // Act
        await _sut.PedirSeleccionadosCommand.ExecuteAsync(null);

        // Assert: se incorpora solo el que la vista previa informó sin incorporar, y el segundo modal ya no lo ofrece.
        _dialogService.Received(1).MostrarIncorporacion(Arg.Is<IncorporarArticulosModalViewModel>(m => m.Items.Single().CodigoProveedor == "SKU-51"));
        await _proveedorService.Received(1).IncorporarArticulosATiendaAsync(Arg.Any<IncorporarCatalogoArticulosDto>(), Arg.Any<CancellationToken>());
        _pedidoDialogService.Received(1).MostrarPedirArticulos(Arg.Any<VistaPreviaPedidoDto>(), Arg.Any<IReadOnlyList<string>>(), false);
        await _pedidoService.Received(1).AgregarVariosAlPedidoAsync(
            Arg.Is<AgregarVariosAlPedidoDto>(d => d.Renglones.Count == 2),
            Arg.Any<CancellationToken>());
        // La incorporación se confirma con su aviso flotante; el aviso de la página queda solo para el pedido.
        _dialogService.Received(1).MostrarAviso(
            "1 artículo(s) incorporados a la tienda correctamente.",
            TipoAvisoFlotanteEnum.Exito,
            Arg.Any<TimeSpan?>());
        _sut.MensajeEstado.Should().Be("Se agregó al borrador #12 (Prov 1).");
    }

    [Fact]
    public async Task PedirSeleccionadosCommand_RechazaIncorporar_PideSoloLosVinculados()
    {
        // Arrange
        var (vinculado, sinIncorporar) = await CargarCatalogoParaPedirAsync();
        vinculado.EstaSeleccionado = true;
        sinIncorporar.EstaSeleccionado = true;
        ConfigurarVistaPrevia(51);
        ConfigurarGuardado();
        _pedidoDialogService.MostrarPedirArticulos(default!, default!, default).ReturnsForAnyArgs(Confirmada(50));

        // Act
        await _sut.PedirSeleccionadosCommand.ExecuteAsync(null);

        // Assert
        _dialogService.DidNotReceiveWithAnyArgs().MostrarIncorporacion(default!);
        await _pedidoService.Received(1).AgregarVariosAlPedidoAsync(
            Arg.Is<AgregarVariosAlPedidoDto>(d => d.Renglones.Single().IdCatalogoProveedor == 50),
            Arg.Any<CancellationToken>());
        _sut.ItemsCatalogo.Should().OnlyContain(i => !i.EstaSeleccionado);
    }

    [Fact]
    public async Task PedirItemCommand_IncorporacionCancelada_VuelveAlPedidoConLosVinculados()
    {
        // Arrange
        var (_, sinIncorporar) = await CargarCatalogoParaPedirAsync();
        ConfigurarVistaPrevia(51);
        _pedidoDialogService.MostrarPedirArticulos(Arg.Any<VistaPreviaPedidoDto>(), Arg.Any<IReadOnlyList<string>>(), true)
            .Returns(RespuestaPedirArticulos.IncorporarPrimero);
        _pedidoDialogService.MostrarPedirArticulos(Arg.Any<VistaPreviaPedidoDto>(), Arg.Any<IReadOnlyList<string>>(), false)
            .Returns(RespuestaPedirArticulos.Cancelada);
        _dialogService.MostrarIncorporacion(Arg.Any<IncorporarArticulosModalViewModel>()).Returns(false);

        // Act
        await _sut.PedirItemCommand.ExecuteAsync(sinIncorporar);

        // Assert
        await _proveedorService.DidNotReceiveWithAnyArgs().IncorporarArticulosATiendaAsync(default!, default);
        _pedidoDialogService.Received(1).MostrarPedirArticulos(Arg.Any<VistaPreviaPedidoDto>(), Arg.Any<IReadOnlyList<string>>(), false);
        await _pedidoService.DidNotReceiveWithAnyArgs().AgregarVariosAlPedidoAsync(default!, default);
        _sut.TieneMensajeError.Should().BeFalse();
    }

    [Fact]
    public async Task PedirItemCommand_ModalCancelado_NoGuardaNada()
    {
        // Arrange
        var (vinculado, _) = await CargarCatalogoParaPedirAsync();
        ConfigurarVistaPrevia();
        _pedidoDialogService.MostrarPedirArticulos(default!, default!, default).ReturnsForAnyArgs(RespuestaPedirArticulos.Cancelada);

        // Act
        await _sut.PedirItemCommand.ExecuteAsync(vinculado);

        // Assert
        await _pedidoService.DidNotReceiveWithAnyArgs().AgregarVariosAlPedidoAsync(default!, default);
        _sut.TieneMensajeEstado.Should().BeFalse();
        _sut.TieneMensajeError.Should().BeFalse();
    }

    [Fact]
    public async Task PedirItemCommand_ServicioRechazaElLote_MuestraElMotivoEnLinea()
    {
        // Arrange
        var (vinculado, _) = await CargarCatalogoParaPedirAsync();
        ConfigurarVistaPrevia();
        _pedidoDialogService.MostrarPedirArticulos(default!, default!, default).ReturnsForAnyArgs(Confirmada(50));
        _pedidoService.AgregarVariosAlPedidoAsync(Arg.Any<AgregarVariosAlPedidoDto>(), Arg.Any<CancellationToken>())
            .Returns<ResultadoAgregarAlPedidoDto>(_ => throw new DomainException("Otra terminal modificó el borrador."));

        // Act
        await _sut.PedirItemCommand.ExecuteAsync(vinculado);

        // Assert
        _sut.MensajeError.Should().Be("Otra terminal modificó el borrador.");
        _sut.TieneMensajeEstado.Should().BeFalse();
    }

    [Fact]
    public async Task PedirItemCommand_SinUsuarioEnSesion_NoConsultaNiAbreElModal()
    {
        // Arrange
        var (vinculado, _) = await CargarCatalogoParaPedirAsync();
        _session.IdUsuario.Returns((int?)null);

        // Act
        await _sut.PedirItemCommand.ExecuteAsync(vinculado);

        // Assert
        await _pedidoService.DidNotReceiveWithAnyArgs().ObtenerVistaPreviaAsync(default!, default);
        _pedidoDialogService.DidNotReceiveWithAnyArgs().MostrarPedirArticulos(default!, default!, default);
        _sut.MensajeError.Should().Contain("No hay un usuario en sesión");
    }

    [Fact]
    public async Task PedirItemCommand_Cajero_NoPuedePedirNiConsulta()
    {
        // Arrange
        var (vinculado, _) = await CargarCatalogoParaPedirAsync();
        _session.EsEncargado.Returns(false);

        // Act
        await _sut.PedirItemCommand.ExecuteAsync(vinculado);

        // Assert
        _sut.PuedePedir.Should().BeFalse();
        await _pedidoService.DidNotReceiveWithAnyArgs().ObtenerVistaPreviaAsync(default!, default);
    }

    [Fact]
    public async Task PedirSeleccionadosCommand_SinSeleccion_PideSeleccionarAlMenosUno()
    {
        // Arrange
        await CargarCatalogoParaPedirAsync();

        // Act
        await _sut.PedirSeleccionadosCommand.ExecuteAsync(null);

        // Assert
        _sut.MensajeError.Should().Be("Seleccione al menos un artículo del catálogo para pedir.");
        await _pedidoService.DidNotReceiveWithAnyArgs().ObtenerVistaPreviaAsync(default!, default);
    }
}
