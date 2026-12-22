using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Retail.Domain.Enums;
using Retail.Infrastructure.Persistence.Context;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests;

/// <summary>
/// Verifica que la migración AgregarDescuentos marque como descuentos de tipo Monto los importes ya guardados, antes de
/// crear las restricciones CHECK.
/// </summary>
public class MigracionAgregarDescuentosTests : IAsyncLifetime, IDisposable
{
    private const string MigracionAnterior = "20261222204600_AgregarCodigosBarrasAdicionales";

    private readonly string _dbName = $"RetailDb_Test_MigDescuentos_{Guid.NewGuid():N}";
    private RetailDbContext _context = null!;

    public async Task InitializeAsync()
    {
        var options = new DbContextOptionsBuilder<RetailDbContext>()
            .UseSqlServer(ServidorDePruebas.CadenaDeConexion(_dbName))
            .Options;

        _context = new RetailDbContext(options);
        await _context.GetService<IMigrator>().MigrateAsync(MigracionAnterior);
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
    public async Task Up_DocumentosConDescuento_QuedanComoMontoYLosDemasSinDescuento()
    {
        // Arrange: las claves foráneas se desactivan, solo importan las columnas de importes.
        await _context.Database.ExecuteSqlRawAsync(
            """
            ALTER TABLE VENTAS NOCHECK CONSTRAINT ALL;
            ALTER TABLE PRESUPUESTOS NOCHECK CONSTRAINT ALL;
            INSERT INTO VENTAS (id_turno, id_usuario, fecha_hora, subtotal, descuento, total, created_at)
            VALUES (1, 1, SYSUTCDATETIME(), 1000, 150, 850, SYSUTCDATETIME()),
                   (1, 1, SYSUTCDATETIME(), 500, 0, 500, SYSUTCDATETIME());
            INSERT INTO PRESUPUESTOS (id_usuario, fecha_emision, fecha_vencimiento, subtotal, descuento, total, estado, created_at)
            VALUES (1, SYSUTCDATETIME(), '2026-12-31', 2000, 200, 1800, 'Pendiente', SYSUTCDATETIME());
            """);

        // Act
        await _context.GetService<IMigrator>().MigrateAsync();

        // Assert
        var ventas = await _context.Ventas
            .AsNoTracking()
            .OrderBy(v => v.Id)
            .Select(v => new { v.TipoDescuento, v.ValorDescuento, v.DescuentoItems })
            .ToListAsync();
        ventas.Should().Equal(
            new { TipoDescuento = (TipoDescuentoEnum?)TipoDescuentoEnum.Monto, ValorDescuento = (decimal?)150m, DescuentoItems = 0m },
            new { TipoDescuento = (TipoDescuentoEnum?)null, ValorDescuento = (decimal?)null, DescuentoItems = 0m });

        var presupuesto = await _context.Presupuestos.AsNoTracking().SingleAsync();
        presupuesto.TipoDescuento.Should().Be(TipoDescuentoEnum.Monto);
        presupuesto.ValorDescuento.Should().Be(200m);
    }
}
