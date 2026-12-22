using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Backups;

/// <summary>
/// Vuelta atrás automática de una actualización (AU-22) contra SQL Server: la base vuelve a la copia previa aunque la
/// migración haya cambiado el esquema, y el mismo contexto del agente puede registrar después el fallo.
/// </summary>
public class RestauracionPreMigracionIntegracionTests : RestauracionIntegracionBase
{
    [Fact]
    public async Task RestaurarAsync_TrasUnaMigracionFallida_VuelveALaCopiaYElAgenteRegistraElFallo()
    {
        // Arrange
        await PrepararBaseConGerenteAsync();
        await AgregarCategoriaAsync(CadenaVigente, "Antes");
        var ahora = DateTime.UtcNow;
        await using var scope = Servicios.CreateAsyncScope();
        var registros = scope.ServiceProvider.GetRequiredService<IRepository<RegistroActualizacion>>();
        var unidad = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var registro = RegistroActualizacion.Aprobar(VersionProducto.Parse("9.9.9"), ahora, IdGerente, NombreGerente, ahora);
        await registros.AddAsync(registro);
        await unidad.SaveChangesAsync();

        // La copia la toma otro proceso (el "migrar" de la versión nueva), que además deja el esquema a medio cambiar.
        await EnScopeAsync(sp => sp.GetRequiredService<IBackupService>().CrearBackupDelSistemaAsync(TipoBackupEnum.PreMigracion));
        await AgregarCategoriaAsync(CadenaVigente, "Después");
        await using (var migrada = ContextoDe(CadenaVigente))
        {
            await migrada.Database.ExecuteSqlRawAsync("ALTER TABLE CATEGORIAS ADD columna_nueva int NULL;");
        }

        // Act
        var restaurada = await scope.ServiceProvider.GetRequiredService<IRestauracionPreMigracion>().RestaurarAsync(ahora);
        registro.RegistrarFallo("migrar falló", DateTime.UtcNow);
        await registros.UpdateAsync(registro);
        await unidad.SaveChangesAsync();

        // Assert
        restaurada.Should().BeTrue();
        (await CategoriasDeAsync(Vigente)).Should().Contain("Antes").And.NotContain("Después");
        (await ListarBasesAnterioresAsync()).Should().ContainSingle();

        await using var contexto = ContextoDe(CadenaVigente);
        (await contexto.Set<RegistroActualizacion>().SingleAsync()).Estado.Should().Be(EstadoActualizacionEnum.Fallida);
        (await contexto.RegistrosBackup.SingleAsync()).Estado.Should().Be(EstadoBackupEnum.Verificado);
        (await contexto.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS [Value] FROM sys.columns WHERE name = 'columna_nueva'").SingleAsync()).Should().Be(0);
    }
}
