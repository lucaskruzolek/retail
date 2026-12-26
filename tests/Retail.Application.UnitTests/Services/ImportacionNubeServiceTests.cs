using System.Linq.Expressions;
using FluentAssertions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.Application.DTOs.Listas;
using Retail.Application.DTOs.Nube;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Application.Services;
using Retail.Application.UnitTests.TestData;
using Retail.Domain.Entities;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.Application.UnitTests.Services;

public class ImportacionNubeServiceTests
{
    private const int IdUsuario = 2;

    private readonly IBandejaNube _bandeja = Substitute.For<IBandejaNube>();
    private readonly IListaService _listaService = Substitute.For<IListaService>();
    private readonly IRepository<ListaArticulos> _listas = Substitute.For<IRepository<ListaArticulos>>();
    private readonly IRepository<Presupuesto> _presupuestos = Substitute.For<IRepository<Presupuesto>>();
    private readonly IRepository<Articulo> _articulos = Substitute.For<IRepository<Articulo>>();
    private readonly IRepository<Cliente> _clientes = Substitute.For<IRepository<Cliente>>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly ImportacionNubeService _sut;

    public ImportacionNubeServiceTests()
    {
        _bandeja.EstaConfigurada.Returns(true);
        _bandeja.ObtenerListasAsync(Arg.Any<CancellationToken>()).Returns([]);
        _bandeja.ObtenerPresupuestosAsync(Arg.Any<CancellationToken>()).Returns([]);
        _listas.FindAsync(Arg.Any<Expression<Func<ListaArticulos, bool>>>(), true, Arg.Any<CancellationToken>()).Returns([]);
        _presupuestos.FindAsync(Arg.Any<Expression<Func<Presupuesto, bool>>>(), true, Arg.Any<CancellationToken>()).Returns([]);

        // El catálogo ya cambió a 999: lo cotizado en la nube no debe depender de él.
        _articulos.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), true, Arg.Any<CancellationToken>())
            .Returns([new Articulo { Id = 10, Descripcion = "Cuaderno", PrecioVenta = 999m }]);

        _sut = new ImportacionNubeService(
            _bandeja, _listaService, _listas, _presupuestos, _articulos, _clientes, _unitOfWork, RelojDePrueba.EnQuinceDeOctubre());
    }

    [Fact]
    public async Task ImportarAsync_SinAccesoConfigurado_NoConsultaLaNube()
    {
        _bandeja.EstaConfigurada.Returns(false);

        (await _sut.ImportarAsync(IdUsuario)).HayNovedades.Should().BeFalse();

        await _bandeja.DidNotReceiveWithAnyArgs().ObtenerListasAsync(default);
    }

    [Fact]
    public async Task ImportarAsync_ListaPendiente_LaCreaConElUsuarioYAvisaALaNube()
    {
        var pendiente = PrepararLista();
        _listaService.CrearAsync(Arg.Any<CrearListaDto>(), Arg.Any<CancellationToken>()).Returns(ListaCreada(7));

        var resultado = await _sut.ImportarAsync(IdUsuario);

        resultado.ListasImportadas.Should().Be(1);
        await _listaService.Received(1).CrearAsync(
            Arg.Is<CrearListaDto>(d => d.IdOrigenNube == pendiente.Id && d.IdUsuario == IdUsuario && d.Nombre == "1.º A" && d.Renglones[0].Cantidad == 3),
            Arg.Any<CancellationToken>());
        await _bandeja.Received(1).MarcarListaImportadaAsync(pendiente.Id, 7, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ImportarAsync_ListaYaImportada_SoloCompletaElAviso()
    {
        var pendiente = PrepararLista();
        var existente = ListaArticulos.Crear("1.º A", IdUsuario, [new RenglonAListar(10, 3)], idOrigenNube: pendiente.Id);
        existente.Id = 7;
        _listas.FindAsync(Arg.Any<Expression<Func<ListaArticulos, bool>>>(), true, Arg.Any<CancellationToken>()).Returns([existente]);

        (await _sut.ImportarAsync(IdUsuario)).HayNovedades.Should().BeFalse();

        await _listaService.DidNotReceiveWithAnyArgs().CrearAsync(default!, default);
        await _bandeja.Received(1).MarcarListaImportadaAsync(pendiente.Id, 7, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ImportarAsync_NombreRepetido_LaRechazaConElMotivoYSigueConLosPresupuestos()
    {
        var pendiente = PrepararLista();
        PrepararPresupuesto();
        _listaService.CrearAsync(Arg.Any<CrearListaDto>(), Arg.Any<CancellationToken>()).ThrowsAsync(new DomainException("Ya existe una lista."));

        var resultado = await _sut.ImportarAsync(IdUsuario);

        resultado.Rechazos.Should().ContainSingle().Which.Should().Contain("1.º A").And.Contain("Ya existe una lista.");
        resultado.PresupuestosImportados.Should().Be(1);
        await _bandeja.Received(1).RechazarListaAsync(pendiente.Id, "Ya existe una lista.", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ImportarAsync_ErrorTecnico_LaDejaPendienteYSigue()
    {
        PrepararLista();
        PrepararPresupuesto();
        _listaService.CrearAsync(Arg.Any<CrearListaDto>(), Arg.Any<CancellationToken>()).ThrowsAsync(new TimeoutException());

        var resultado = await _sut.ImportarAsync(IdUsuario);

        resultado.Fallidos.Should().ContainSingle();
        resultado.PresupuestosImportados.Should().Be(1);
        await _bandeja.DidNotReceiveWithAnyArgs().RechazarListaAsync(default, default!, default);
    }

    [Fact]
    public async Task ImportarAsync_FallaElAvisoALaNube_CuentaComoImportada()
    {
        PrepararLista();
        _listaService.CrearAsync(Arg.Any<CrearListaDto>(), Arg.Any<CancellationToken>()).Returns(ListaCreada(7));
        _bandeja.MarcarListaImportadaAsync(default, default, default).ThrowsAsyncForAnyArgs(new NubeNoDisponibleException());

        (await _sut.ImportarAsync(IdUsuario)).ListasImportadas.Should().Be(1);
    }

    [Fact]
    public async Task ImportarAsync_PrecioDelCatalogoCambio_RespetaElPrecioLaFechaYElVencimientoCotizados()
    {
        var pendiente = PrepararPresupuesto();
        Presupuesto? guardado = null;
        await _presupuestos.AddAsync(Arg.Do<Presupuesto>(p => guardado = p), Arg.Any<CancellationToken>());

        (await _sut.ImportarAsync(IdUsuario)).PresupuestosImportados.Should().Be(1);

        guardado!.Total.Should().Be(200m);
        guardado.Detalles.Should().ContainSingle().Which.PrecioUnitarioPactado.Should().Be(100m);
        guardado.FechaEmision.Should().Be(pendiente.FechaEmisionUtc);
        guardado.FechaVencimiento.Should().Be(pendiente.FechaVencimiento);
        guardado.IdUsuario.Should().Be(IdUsuario);
    }

    [Fact]
    public async Task ImportarAsync_ArticuloInexistente_RechazaElPresupuesto()
    {
        var pendiente = PrepararPresupuesto();
        _articulos.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), true, Arg.Any<CancellationToken>()).Returns([]);

        (await _sut.ImportarAsync(IdUsuario)).Rechazos.Should().ContainSingle().Which.Should().Contain("Cuaderno");

        await _bandeja.Received(1).RechazarPresupuestoAsync(pendiente.Id, Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _presupuestos.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task ImportarAsync_TotalQueNoCoincide_RechazaElPresupuesto()
    {
        PrepararPresupuesto(total: 150m);

        (await _sut.ImportarAsync(IdUsuario)).Rechazos.Should().ContainSingle().Which.Should().Contain("total");
    }

    [Fact]
    public async Task ImportarAsync_SinConexion_LoInforma()
    {
        _bandeja.ObtenerListasAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new NubeNoDisponibleException());

        await _sut.Invoking(s => s.ImportarAsync(IdUsuario)).Should().ThrowAsync<NubeNoDisponibleException>();
    }

    private ListaPendienteDto PrepararLista()
    {
        var pendiente = new ListaPendienteDto(Guid.NewGuid(), "1.º A", [new RenglonListaPendienteDto(10, 3)]);
        _bandeja.ObtenerListasAsync(Arg.Any<CancellationToken>()).Returns([pendiente]);
        return pendiente;
    }

    private PresupuestoPendienteDto PrepararPresupuesto(decimal total = 200m)
    {
        // 01:30 UTC del 2 es todavía el 1 en Argentina: la vigencia de 15 días vence el 16.
        var pendiente = new PresupuestoPendienteDto
        {
            Id = Guid.NewGuid(),
            Titulo = "Escuela 4",
            FechaEmisionUtc = new DateTime(2026, 10, 2, 1, 30, 0, DateTimeKind.Utc),
            FechaVencimiento = new DateOnly(2026, 10, 16),
            Total = total,
            Renglones = [new RenglonPresupuestoPendienteDto(10, "Cuaderno", 2, 100m)]
        };
        _bandeja.ObtenerPresupuestosAsync(Arg.Any<CancellationToken>()).Returns([pendiente]);
        return pendiente;
    }

    private static ListaDto ListaCreada(int id)
    {
        return new ListaDto { IdLista = id, Nombre = "1.º A", FechaModificacion = DateTime.UtcNow, Renglones = [], TotalEstimado = 0m };
    }
}
