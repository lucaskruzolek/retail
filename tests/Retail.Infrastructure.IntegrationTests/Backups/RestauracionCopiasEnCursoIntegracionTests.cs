using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Backups;

/// <summary>
/// Restauración de punta a punta (ver <see cref="RestauracionIntegracionBase"/>): convivencia con copias en curso, el
/// bloqueo entre copias y restauraciones, y el cierre de copias huérfanas (B-0).
/// </summary>
public sealed class RestauracionCopiasEnCursoIntegracionTests : RestauracionIntegracionBase
{
    // ───────────────────── Bloqueo ─────────────────────

    [Fact]
    public async Task CrearBackupManualAsync_RestauracionEnCurso_LanzaBackupFallidoYFuncionaAlLiberar()
    {
        // Arrange
        await PrepararBaseConGerenteAsync();
        await using var scopeRestauracion = Servicios.CreateAsyncScope();
        var bloqueo = scopeRestauracion.ServiceProvider.GetRequiredService<IBloqueoRestauracion>();
        var exclusividad = await bloqueo.AdquirirExclusivoAsync();

        // Act
        Func<Task> conBloqueo = () => CrearBackupManualAsync();
        try
        {
            await conBloqueo.Should().ThrowAsync<BackupFallidoException>();
        }
        finally
        {
            await exclusividad.DisposeAsync();
        }

        var resultado = await CrearBackupManualAsync();

        // Assert
        File.Exists(resultado.RutaArchivo).Should().BeTrue();
        resultado.RegistradaEnHistorial.Should().BeTrue();
    }

    // ───────────────────── Copias huérfanas (B-0) ─────────────────────

    /// <summary>
    /// Deja en la vigente una copia <c>EnCurso</c> cuyo proceso "murió": nadie sostiene el bloqueo compartido.
    /// </summary>
    private async Task<Guid> InsertarCopiaHuerfanaEnLaVigenteAsync(bool murioVerificando = false)
    {
        await using var contexto = ContextoDe(CadenaVigente);
        var ultimaMigracion = contexto.Database.GetMigrations().Last();
        var huerfana = RegistroBackup.Iniciar(
            TipoBackupEnum.Automatico, null, null, Path.Combine(Directorio, "huerfana.bak"), ultimaMigracion, "1.0.0");
        if (murioVerificando)
        {
            // El motor terminó el BACKUP y el proceso murió antes de marcar la copia como verificada.
            huerfana.RegistrarExito(4096, new string('a', 64));
        }

        contexto.RegistrosBackup.Add(huerfana);
        await contexto.SaveChangesAsync();
        return huerfana.Referencia;
    }

    [Fact]
    public async Task CrearBackupManualAsync_OtraCopiaViva_NoCierraNiTocaSuRegistro()
    {
        // Arrange: una copia legítima en vuelo (EnCurso y con el bloqueo compartido tomado), detenida a mitad del BACKUP.
        await PrepararBaseConGerenteAsync();
        Compuerta.Armada = true;
        var primera = Task.Run(CrearBackupManualAsync);
        await Compuerta.Entro.WaitAsync(TimeSpan.FromSeconds(30));

        // Act: otra copia arranca: su B-0 no puede tomar el exclusivo, así que no debe tocar nada.
        var segunda = () => CrearBackupManualAsync();

        // Assert
        await segunda.Should().ThrowAsync<DomainException>().WithMessage("*en curso*");
        await using (var contexto = ContextoDe(CadenaVigente))
        {
            var enCurso = await contexto.RegistrosBackup.AsNoTracking().SingleAsync();
            enCurso.Estado.Should().Be(EstadoBackupEnum.EnCurso, "la copia viva sigue su camino");
            enCurso.MensajeError.Should().BeNull();
        }

        Compuerta.Liberar();
        var resultado = await primera;
        await using var final = ContextoDe(CadenaVigente);
        (await final.RegistrosBackup.AsNoTracking().SingleAsync(r => r.Referencia == resultado.Referencia))
            .Estado.Should().Be(EstadoBackupEnum.Verificado);
    }

    [Fact]
    public async Task CrearBackupManualAsync_ConUnaCopiaExitosaSinVerificarYSusRestos_LaCierraComoFallidaYBorraLosArchivos()
    {
        // Arrange: el proceso murió durante la verificación; quedaron el .bak y el manifiesto parciales en el directorio.
        await PrepararBaseConGerenteAsync();
        var referenciaHuerfana = await InsertarCopiaHuerfanaEnLaVigenteAsync(murioVerificando: true);
        var bakHuerfano = Path.Combine(Directorio, "huerfana.bak");
        var jsonHuerfano = Path.Combine(Directorio, "huerfana.json");
        await File.WriteAllBytesAsync(bakHuerfano, [1, 2, 3]);
        await File.WriteAllTextAsync(jsonHuerfano, "{}");

        // Act
        var resultado = await CrearBackupManualAsync();

        // Assert: Exitoso quedaba para siempre ocupando un lugar de la retención; ahora Fallido y sin archivos.
        await using var contexto = ContextoDe(CadenaVigente);
        var registros = await contexto.RegistrosBackup.AsNoTracking().ToListAsync();
        var huerfana = registros.Single(r => r.Referencia == referenciaHuerfana);
        huerfana.Estado.Should().Be(EstadoBackupEnum.Fallido);
        huerfana.MensajeError.Should().Be(RegistroBackup.MensajeCopiaHuerfana);
        File.Exists(bakHuerfano).Should().BeFalse();
        File.Exists(jsonHuerfano).Should().BeFalse();
        registros.Single(r => r.Referencia == resultado.Referencia).Estado.Should().Be(EstadoBackupEnum.Verificado);
    }

    [Fact]
    public async Task CrearBackupManualAsync_ConUnaCopiaHuerfanaEnLaVigente_LaCierraComoFallidaYCopia()
    {
        // Arrange
        await PrepararBaseConGerenteAsync();
        var referenciaHuerfana = await InsertarCopiaHuerfanaEnLaVigenteAsync();

        // Act
        var resultado = await CrearBackupManualAsync();

        // Assert
        resultado.RegistradaEnHistorial.Should().BeTrue();
        await using var contexto = ContextoDe(CadenaVigente);
        var registros = await contexto.RegistrosBackup.AsNoTracking().ToListAsync();
        var huerfana = registros.Single(r => r.Referencia == referenciaHuerfana);
        huerfana.Estado.Should().Be(EstadoBackupEnum.Fallido);
        huerfana.MensajeError.Should().Be(RegistroBackup.MensajeCopiaHuerfana);
        registros.Single(r => r.Referencia == resultado.Referencia).Estado.Should().Be(EstadoBackupEnum.Verificado);
    }

    [Fact]
    public async Task RestaurarDesdeHistorialAsync_ConUnaCopiaHuerfanaEnLaVigente_LaCierraYElHistorialRestauradoLaConserva()
    {
        // Arrange: sin B-0, la copia huérfana rechazaría la restauración incluso en una recuperación ante desastres.
        var copia = await PrepararCopiaConDatosAYCambiarABAsync();
        var referenciaHuerfana = await InsertarCopiaHuerfanaEnLaVigenteAsync();

        // Act
        var resultado = await RestaurarDesdeHistorialAsync(copia.Referencia);

        // Assert
        resultado.Advertencias.Should().Contain("Se cerró 1 copia de seguridad interrumpida en la base vigente.");
        await using var contexto = ContextoDe(CadenaVigente);
        var registros = await contexto.RegistrosBackup.AsNoTracking().ToListAsync();
        var huerfana = registros.Single(r => r.Referencia == referenciaHuerfana);
        huerfana.Estado.Should().Be(EstadoBackupEnum.Fallido);
        huerfana.MensajeError.Should().Be(RegistroBackup.MensajeCopiaHuerfana);
        registros.Should().NotContain(r => r.Estado == EstadoBackupEnum.EnCurso);
    }
}
