using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Retail.Domain.Entities;
using Retail.Domain.ValueObjects;
using Retail.Infrastructure.Persistence.Context;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests;

/// <summary>
/// Persistencia del formato de planilla recordado por proveedor (FP-1, FP-3) contra SQL Server Express.
/// </summary>
public class FormatoPlanillaPersistenciaTests : IAsyncLifetime, IDisposable
{
    private readonly string _dbName = $"RetailDb_Test_Formato_{Guid.NewGuid():N}";
    private RetailDbContext _context = null!;

    public async Task InitializeAsync()
    {
        var options = new DbContextOptionsBuilder<RetailDbContext>()
            .UseSqlServer(ServidorDePruebas.CadenaDeConexion(_dbName))
            .Options;

        _context = new RetailDbContext(options);
        await _context.Database.CrearDesdePlantillaAsync();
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
    public async Task GuardarProveedor_ConFormatoDePlanilla_LoRecuperaEnUnContextoNuevo()
    {
        var proveedor = Proveedor.Crear("Distribuidora Formato", "30-71234567-1");
        proveedor.RecordarFormatoPlanilla(FormatoPlanilla.Crear("COD", "DESC", "COSTO", null, "RUBRO", "CAT", "MARCA", 3));
        _context.Proveedores.Add(proveedor);
        await _context.SaveChangesAsync();

        await using var otroContexto = CrearContextoNuevo();
        var leido = await otroContexto.Proveedores.SingleAsync(p => p.Id == proveedor.Id);

        leido.FormatoPlanilla.Should().NotBeNull();
        leido.FormatoPlanilla!.Should().BeEquivalentTo(new
        {
            ColumnaCodigo = "COD",
            ColumnaDescripcion = "DESC",
            ColumnaPrecioCosto = "COSTO",
            ColumnaCodigoBarras = (string?)null,
            ColumnaRubro = "RUBRO",
            ColumnaCategoria = "CAT",
            ColumnaMarca = "MARCA",
            FilaEncabezado = 3
        });
    }

    [Fact]
    public async Task GuardarProveedor_SinFormatoDePlanilla_LoRecuperaComoNulo()
    {
        var proveedor = Proveedor.Crear("Distribuidora Sin Formato", "30-71234567-1");
        _context.Proveedores.Add(proveedor);
        await _context.SaveChangesAsync();

        await using var otroContexto = CrearContextoNuevo();
        var leido = await otroContexto.Proveedores.SingleAsync(p => p.Id == proveedor.Id);

        leido.FormatoPlanilla.Should().BeNull();
    }

    [Fact]
    public async Task RecordarFormatoPlanilla_ProveedorYaGuardado_ReemplazaElFormatoAnterior()
    {
        var proveedor = Proveedor.Crear("Distribuidora Cambio", "30-71234567-1");
        proveedor.RecordarFormatoPlanilla(FormatoPlanilla.Crear("A", "B", "C", "D", "E", "F", "G", 1));
        _context.Proveedores.Add(proveedor);
        await _context.SaveChangesAsync();

        proveedor.RecordarFormatoPlanilla(FormatoPlanilla.Crear("COD", "DESC", "COSTO", null, null, null, null, 2));
        await _context.SaveChangesAsync();

        await using var otroContexto = CrearContextoNuevo();
        var leido = await otroContexto.Proveedores.SingleAsync(p => p.Id == proveedor.Id);

        leido.FormatoPlanilla!.ColumnaCodigo.Should().Be("COD");
        leido.FormatoPlanilla.ColumnaCodigoBarras.Should().BeNull();
        leido.FormatoPlanilla.FilaEncabezado.Should().Be(2);
    }

    private RetailDbContext CrearContextoNuevo()
    {
        var options = new DbContextOptionsBuilder<RetailDbContext>()
            .UseSqlServer(ServidorDePruebas.CadenaDeConexion(_dbName))
            .Options;

        return new RetailDbContext(options);
    }
}
