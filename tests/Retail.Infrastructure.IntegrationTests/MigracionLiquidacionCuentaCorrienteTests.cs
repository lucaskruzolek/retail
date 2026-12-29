using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Retail.Infrastructure.Persistence.Context;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests;

/// <summary>
/// Verifica contra SQL Server la migración LiquidacionCuentaCorrienteFacturaUnica (RF-39): decide qué ventas anteriores
/// siguen pendientes según el saldo de cada cliente, sin cambiar ningún importe.
/// </summary>
public class MigracionLiquidacionCuentaCorrienteTests : IAsyncLifetime, IDisposable
{
    private const string MigracionAnterior = "20261229145437_AgregarSinLimiteCredito";

    private readonly string _dbName = $"RetailDb_Test_MigLiq_{Guid.NewGuid():N}";
    private RetailDbContext _context = null!;

    public Task InitializeAsync()
    {
        _context = new RetailDbContext(new DbContextOptionsBuilder<RetailDbContext>()
            .UseSqlServer(ServidorDePruebas.CadenaDeConexion(_dbName))
            .Options);
        return Task.CompletedTask;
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
    public async Task Up_VentasDeCuentaCorriente_QuedanPendientesSoloLasMasNuevasQueCubrenElSaldo()
    {
        // Arrange: cada cliente compró 100, 200 y 300 (de la más vieja a la más nueva) y tiene un saldo distinto.
        // El número de documento identifica el caso.
        var migrator = _context.GetService<IMigrator>();
        await migrator.MigrateAsync(MigracionAnterior);
        await _context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO ROLES (nombre_rol, descripcion, created_at) VALUES ('Cajero', 'Mostrador', SYSUTCDATETIME());
            INSERT INTO USUARIOS (nombre_usuario, password_hash, nombre, apellido, id_rol, created_at)
            VALUES ('cajero1', 'hash', 'Cajero', 'Uno', (SELECT TOP 1 id_rol FROM ROLES), SYSUTCDATETIME());
            INSERT INTO TERMINALES (nombre, nombre_equipo, created_at) VALUES ('Terminal 1', 'PC-1', SYSUTCDATETIME());
            INSERT INTO TURNOS_CAJA (id_usuario, id_terminal, fecha_apertura, saldo_inicial, total_ventas_efectivo, total_ingresos_efectivo,
                total_egresos_efectivo, saldo_teorico_efectivo, total_ventas_electronicas, monto_retenido_en_caja, estado,
                cantidad_ventas, created_at)
            VALUES ((SELECT TOP 1 id_usuario FROM USUARIOS), (SELECT TOP 1 id_terminal FROM TERMINALES), SYSUTCDATETIME(),
                0, 0, 0, 0, 0, 0, 0, 'Abierto', 0, SYSUTCDATETIME());

            INSERT INTO CLIENTES (razon_social_o_nombre, tipo_documento, numero_documento, condicion_iva, tiene_cuenta_corriente,
                limite_credito, sin_limite_credito, saldo_cuenta_corriente, created_at)
            SELECT documento, 'Dni', documento, 'ConsumidorFinal', 1, 10000, 0, saldo, SYSUTCDATETIME()
            FROM (VALUES ('10000001', 0), ('10000002', 300), ('10000003', 350), ('10000004', 600), ('10000005', 900)) c (documento, saldo);

            INSERT INTO VENTAS (id_turno, id_usuario, id_cliente, fecha_hora, subtotal, descuento_items, descuento, total, created_at)
            SELECT (SELECT TOP 1 id_turno FROM TURNOS_CAJA), (SELECT TOP 1 id_usuario FROM USUARIOS), c.id_cliente,
                DATEADD(day, v.dia, '2026-11-01'), v.importe, 0, 0, v.importe, SYSUTCDATETIME()
            FROM CLIENTES c CROSS JOIN (VALUES (1, 100), (2, 200), (3, 300)) v (dia, importe);

            INSERT INTO PAGOS_VENTA (id_venta, medio_pago, monto, created_at)
            SELECT id_venta, 'CuentaCorriente', total, SYSUTCDATETIME() FROM VENTAS;

            -- Una venta de contado no se marca: no tiene nada que cancelar.
            INSERT INTO VENTAS (id_turno, id_usuario, id_cliente, fecha_hora, subtotal, descuento_items, descuento, total, created_at)
            SELECT TOP 1 id_turno, id_usuario, id_cliente, '2026-10-01', 50, 0, 0, 50, SYSUTCDATETIME() FROM VENTAS;
            INSERT INTO PAGOS_VENTA (id_venta, medio_pago, monto, created_at)
            SELECT id_venta, 'Efectivo', total, SYSUTCDATETIME() FROM VENTAS WHERE total = 50;
            """);

        // Act
        await migrator.MigrateAsync();

        // Assert
        var ventas = await _context.Ventas.AsNoTracking()
            .Join(_context.Clientes, v => v.IdCliente, c => c.Id, (v, c) => new { c.NumeroDocumento, v.Total, v.CuentaCorrienteCanceladaEn })
            .ToListAsync();
        var pendientes = ventas
            .Where(v => v.CuentaCorrienteCanceladaEn is null && v.Total != 50m)
            .GroupBy(v => v.NumeroDocumento!)
            .ToDictionary(g => g.Key, g => g.Select(v => v.Total).Order().ToArray());

        pendientes.Should().NotContainKey("10000001", "con saldo cero no debe nada");
        pendientes["10000002"].Should().Equal(300m);
        pendientes["10000003"].Should().Equal([200m, 300m], "la segunda quedó pagada solo en parte: sigue pendiente");
        pendientes["10000004"].Should().Equal(100m, 200m, 300m);
        pendientes["10000005"].Should().Equal([100m, 200m, 300m], "un saldo mayor que las ventas no cancela ninguna");
        ventas.Single(v => v.Total == 50m).CuentaCorrienteCanceladaEn.Should().BeNull();
    }
}
