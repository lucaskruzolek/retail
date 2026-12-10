using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;
using Retail.Infrastructure.Persistence.Context;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Actualizaciones;

/// <summary>
/// Persistencia de <see cref="RegistroActualizacion"/> (AU-10) contra SQL Server Express.
/// </summary>
public class RegistroActualizacionPersistenciaTests : IAsyncLifetime, IDisposable
{
    private static readonly DateTime Ahora = new(2026, 12, 3, 22, 0, 0, DateTimeKind.Utc);

    private readonly string _dbName = $"RetailDb_Test_Actualizacion_{Guid.NewGuid():N}";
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
    public async Task Guardar_AprobacionDeUnGerente_LaRecuperaEnUnContextoNuevo()
    {
        var registro = RegistroActualizacion.Aprobar(VersionProducto.Parse("1.3.0"), Ahora.AddHours(2), 7, "María Gómez", Ahora);
        _context.RegistrosActualizacion.Add(registro);
        await _context.SaveChangesAsync();

        await using var otroContexto = CrearContextoNuevo();
        var leido = await otroContexto.RegistrosActualizacion.SingleAsync(r => r.Id == registro.Id);

        leido.Version.Should().Be("1.3.0");
        leido.Estado.Should().Be(EstadoActualizacionEnum.Aprobada);
        leido.FechaProgramadaUtc.Should().Be(Ahora.AddHours(2));
        leido.IdUsuarioAprobo.Should().Be(7);
        leido.NombreUsuarioAprobo.Should().Be("María Gómez");
        leido.FechaFinUtc.Should().BeNull();
    }

    [Fact]
    public async Task Guardar_AprobacionAutomaticaDelPiloto_ConservaElUsuarioNulo()
    {
        var registro = RegistroActualizacion.AprobarAutomaticamente(VersionProducto.Parse("1.3.0-rc.1"), Ahora);
        _context.RegistrosActualizacion.Add(registro);
        await _context.SaveChangesAsync();

        await using var otroContexto = CrearContextoNuevo();
        var leido = await otroContexto.RegistrosActualizacion.SingleAsync(r => r.Id == registro.Id);

        leido.IdUsuarioAprobo.Should().BeNull();
        leido.NombreUsuarioAprobo.Should().Be(RegistroActualizacion.NombreSistema);
        leido.Version.Should().Be("1.3.0-rc.1");
    }

    [Fact]
    public async Task RegistrarAplicada_RegistroAprobado_PersisteLaTransicion()
    {
        var registro = RegistroActualizacion.Aprobar(VersionProducto.Parse("1.3.0"), Ahora, 7, "María Gómez", Ahora);
        _context.RegistrosActualizacion.Add(registro);
        await _context.SaveChangesAsync();

        registro.RegistrarAplicada(VersionProducto.Parse("1.2.0"), Ahora.AddMinutes(5));
        await _context.SaveChangesAsync();

        await using var otroContexto = CrearContextoNuevo();
        var leido = await otroContexto.RegistrosActualizacion.SingleAsync(r => r.Id == registro.Id);
        leido.Estado.Should().Be(EstadoActualizacionEnum.Aplicada);
        leido.VersionAnterior.Should().Be("1.2.0");
        leido.FechaFinUtc.Should().Be(Ahora.AddMinutes(5));
    }

    [Fact]
    public async Task RegistrarFallo_RegistroAprobado_PersisteElDetalle()
    {
        var registro = RegistroActualizacion.Aprobar(VersionProducto.Parse("1.3.0"), Ahora, 7, "María Gómez", Ahora);
        _context.RegistrosActualizacion.Add(registro);
        await _context.SaveChangesAsync();

        registro.RegistrarFallo("La migración falló.", Ahora.AddMinutes(1));
        await _context.SaveChangesAsync();

        await using var otroContexto = CrearContextoNuevo();
        var leido = await otroContexto.RegistrosActualizacion.SingleAsync(r => r.Id == registro.Id);
        leido.Estado.Should().Be(EstadoActualizacionEnum.Fallida);
        leido.Detalle.Should().Be("La migración falló.");
    }

    [Fact]
    public async Task Consultar_PorVersionYEstado_EncuentraSoloLaAprobada()
    {
        var aprobada = RegistroActualizacion.Aprobar(VersionProducto.Parse("1.3.0"), Ahora, 7, "María Gómez", Ahora);
        var cancelada = RegistroActualizacion.Aprobar(VersionProducto.Parse("1.2.0"), Ahora, 7, "María Gómez", Ahora);
        cancelada.Cancelar(Ahora.AddMinutes(1));
        _context.RegistrosActualizacion.AddRange(aprobada, cancelada);
        await _context.SaveChangesAsync();

        var pendientes = await _context.RegistrosActualizacion
            .AsNoTracking()
            .Where(r => r.Estado == EstadoActualizacionEnum.Aprobada)
            .Select(r => r.Version)
            .ToListAsync();

        pendientes.Should().Equal("1.3.0");
    }

    [Fact]
    public async Task Guardar_EstadoNoAprobadaSinFechaDeFin_ViolaElCheckDeCoherencia()
    {
        var registro = RegistroActualizacion.Aprobar(VersionProducto.Parse("1.3.0"), Ahora, 7, "María Gómez", Ahora);
        _context.RegistrosActualizacion.Add(registro);
        await _context.SaveChangesAsync();

        // El dominio nunca produce este estado: se fuerza por SQL para comprobar que la base también lo rechaza.
        var accion = () => _context.Database.ExecuteSqlRawAsync(
            "UPDATE REGISTROS_ACTUALIZACION SET estado = 'Aplicada' WHERE id_registro_actualizacion = {0}", registro.Id);

        await accion.Should().ThrowAsync<Microsoft.Data.SqlClient.SqlException>();
    }

    private RetailDbContext CrearContextoNuevo()
    {
        var options = new DbContextOptionsBuilder<RetailDbContext>()
            .UseSqlServer(ServidorDePruebas.CadenaDeConexion(_dbName))
            .Options;

        return new RetailDbContext(options);
    }
}
