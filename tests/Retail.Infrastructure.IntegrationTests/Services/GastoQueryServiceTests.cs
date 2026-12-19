using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Retail.Application.DTOs.Gastos;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Infrastructure.IntegrationTests.TestData;
using Retail.Infrastructure.Persistence.Context;
using Retail.Infrastructure.Persistence.Initialization;
using Retail.Infrastructure.Persistence.Services;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Services;

/// <summary>
/// Consulta de gastos contra SQL Server Express: filtros, suma, orden y baja lógica se resuelven en el motor (Ley 8), y
/// el índice único protege el comprobante de un proveedor.
/// </summary>
public class GastoQueryServiceTests : IAsyncLifetime, IDisposable
{
    private readonly string _dbName = $"RetailDb_Test_Gastos_{Guid.NewGuid():N}";
    private RetailDbContext _context = null!;
    private GastoQueryService _sut = null!;
    private int _idGerente;
    private int _idProveedor;
    private int _secuencia;

    public async Task InitializeAsync()
    {
        var options = new DbContextOptionsBuilder<RetailDbContext>()
            .UseSqlServer(ServidorDePruebas.CadenaDeConexion(_dbName))
            .Options;
        _context = new RetailDbContext(options);
        await _context.Database.CrearDesdePlantillaAsync();
        _sut = new GastoQueryService(_context);

        _context.Roles.Add(new Rol { NombreRol = "Gerente", Descripcion = "Administra el negocio" });
        await _context.SaveChangesAsync();

        var gerente = Usuario.Crear("gerente1", "Gerente", "Uno", "hash", RolUsuarioEnum.Gerente, "gerente@libreria.com");
        _context.Usuarios.Add(gerente);
        var proveedor = Proveedor.Crear("Edenor S.A.", "30-11111111-8");
        _context.Proveedores.Add(proveedor);
        await _context.SaveChangesAsync();

        _idGerente = gerente.Id;
        _idProveedor = proveedor.Id;
        _context.ChangeTracker.Clear();
    }

    public async Task DisposeAsync()
    {
        await _context.Database.EnsureDeletedAsync();
        await _context.DisposeAsync();
    }

    public void Dispose()
    {
        _context?.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Listar_ConElRangoInclusive_TraeLosDelPeriodoDelMasRecienteAlMasAntiguoConSuSuma()
    {
        await GastoAsync(new DateTime(2026, 9, 30), 1m);
        await GastoAsync(new DateTime(2026, 10, 1), 100m);
        await GastoAsync(new DateTime(2026, 10, 15, 18, 30, 0), 50m);
        await GastoAsync(new DateTime(2026, 10, 16), 5_000m);

        var listado = await _sut.ListarAsync(Filtro(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 15)));

        listado.Filas.Select(f => f.Monto).Should().Equal(50m, 100m);
        listado.Total.Should().Be(150m);
    }

    [Fact]
    public async Task Listar_SinGastos_DevuelveListaVaciaYTotalCero()
    {
        var listado = await _sut.ListarAsync(Filtro(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)));

        listado.Filas.Should().BeEmpty();
        listado.Total.Should().Be(0m);
    }

    [Fact]
    public async Task Listar_ConFiltrosDeCategoriaTipoYProveedor_CombinaTodosEnSql()
    {
        await GastoAsync(new DateTime(2026, 10, 2), 10m, CategoriaGastoEnum.Insumos);
        await GastoAsync(new DateTime(2026, 10, 3), 20m, CategoriaGastoEnum.ServiciosPublicos, idProveedor: _idProveedor);
        await GastoAsync(new DateTime(2026, 10, 4), 30m, CategoriaGastoEnum.ServiciosPublicos, Compra.TipoRemito);

        var porCategoria = await _sut.ListarAsync(
            Filtro(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)) with { Categoria = CategoriaGastoEnum.ServiciosPublicos });
        var porTipo = await _sut.ListarAsync(
            Filtro(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)) with { TipoComprobante = Compra.TipoRemito });
        var porProveedor = await _sut.ListarAsync(
            Filtro(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)) with { IdProveedor = _idProveedor });

        porCategoria.Total.Should().Be(50m);
        porTipo.Filas.Should().ContainSingle().Which.Monto.Should().Be(30m);
        porProveedor.Filas.Should().ContainSingle().Which.ProveedorRazonSocial.Should().Be("Edenor S.A.");
    }

    [Fact]
    public async Task Listar_ConUnGastoAnulado_NoLoIncluyeNiLoSuma()
    {
        await GastoAsync(new DateTime(2026, 10, 2), 10m);
        var anulado = await GastoAsync(new DateTime(2026, 10, 3), 999m);
        var entidad = await _context.Gastos.SingleAsync(g => g.Id == anulado);
        entidad.MarkAsDeleted();
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var listado = await _sut.ListarAsync(Filtro(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)));

        listado.Filas.Should().ContainSingle();
        listado.Total.Should().Be(10m);
    }

    [Fact]
    public async Task ObtenerTotal_SumaFacturasYRemitosDelRango()
    {
        await GastoAsync(new DateTime(2026, 10, 2), 10m);
        await GastoAsync(new DateTime(2026, 10, 3), 20m, tipo: Compra.TipoRemito);
        await GastoAsync(new DateTime(2026, 11, 3), 500m);

        var total = await _sut.ObtenerTotalAsync(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31));

        total.Should().Be(30m);
    }

    [Fact]
    public async Task Guardar_MismoComprobanteDelMismoProveedor_ViolaElIndiceUnico()
    {
        var primero = Gasto.Registrar(
            _idGerente, new DateTime(2026, 10, 2), 10m, CategoriaGastoEnum.Otros, "Uno", Compra.TipoFactura, "0001-1", _idProveedor);
        var repetido = Gasto.Registrar(
            _idGerente, new DateTime(2026, 10, 3), 20m, CategoriaGastoEnum.Otros, "Dos", Compra.TipoFactura, "0001-1", _idProveedor);
        _context.Gastos.AddRange(primero, repetido);

        var act = () => _context.SaveChangesAsync();

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task Guardar_RemitosSinNumeroNiProveedor_NoChocanEntreSi()
    {
        _context.Gastos.AddRange(
            Gasto.Registrar(_idGerente, new DateTime(2026, 10, 2), 10m, CategoriaGastoEnum.Otros, "Uno", Compra.TipoRemito, null),
            Gasto.Registrar(_idGerente, new DateTime(2026, 10, 3), 20m, CategoriaGastoEnum.Otros, "Dos", Compra.TipoRemito, null));

        var act = () => _context.SaveChangesAsync();

        await act.Should().NotThrowAsync();
    }

    private static FiltroGastosDto Filtro(DateOnly desde, DateOnly hasta) => new() { Desde = desde, Hasta = hasta };

    private async Task<int> GastoAsync(
        DateTime fechaEmision,
        decimal monto,
        CategoriaGastoEnum categoria = CategoriaGastoEnum.Otros,
        string tipo = Compra.TipoFactura,
        int? idProveedor = null)
    {
        var gasto = Gasto.Registrar(
            _idGerente, fechaEmision, monto, categoria, "Gasto de prueba", tipo, $"0001-{++_secuencia:D8}", idProveedor);
        _context.Gastos.Add(gasto);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
        return gasto.Id;
    }
}
