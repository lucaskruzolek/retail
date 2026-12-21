using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Retail.Application.DTOs.Auth;
using Retail.Application.DTOs.Backups;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Backups;

/// <summary>
/// Restauración de punta a punta (ver <see cref="RestauracionIntegracionBase"/>): caminos felices desde el historial y
/// desde un archivo, y control dual con la credencial de un Gerente y su auditoría (D-30, D-31).
/// </summary>
public sealed class RestauracionAutorizacionIntegracionTests : RestauracionIntegracionBase
{
    // ───────────────────── Caminos felices ─────────────────────

    [Fact]
    public async Task RestaurarDesdeHistorialAsync_CopiaVerificada_DejaLosDatosDeLaCopiaYConservaLaBaseAnterior()
    {
        // Arrange
        var copia = await PrepararCopiaConDatosAYCambiarABAsync();

        // Act
        var resultado = await RestaurarDesdeHistorialAsync(copia.Referencia);

        // Assert: la vigente tiene los datos de la copia; la anterior conserva los cambios posteriores.
        (await CategoriasDeAsync(Vigente)).Should().ContainSingle().Which.Should().Be("Datos A");
        resultado.BaseAnterior.Should().NotBeNullOrWhiteSpace();
        (await ExisteBaseAsync(resultado.BaseAnterior!)).Should().BeTrue();
        (await CategoriasDeAsync(resultado.BaseAnterior!)).Should().BeEquivalentTo("Datos A", "Datos B");
        (await ExisteBaseAsync($"{Vigente}_Restaurando")).Should().BeFalse("la temporal pasó a ser la vigente");

        resultado.ReferenciaCopia.Should().Be(copia.Referencia);
        resultado.ReferenciaCopiaPrevia.Should().NotBeNull();
        resultado.Advertencias.Should().NotBeEmpty();
        resultado.Advertencias[0].Should().Be(ResultadoRestauracionDto.AvisoConciliacionArca);

        await using var contexto = ContextoDe(CadenaVigente);

        // R-18: dentro del .bak la copia restaurada estaba EnCurso; al restaurarla se cierra como Verificado.
        var registros = await contexto.RegistrosBackup.AsNoTracking().ToListAsync();
        registros.Single(r => r.Referencia == copia.Referencia).Estado.Should().Be(EstadoBackupEnum.Verificado);

        var previa = registros.Single(r => r.Referencia == resultado.ReferenciaCopiaPrevia);
        previa.Estado.Should().Be(EstadoBackupEnum.Verificado);
        previa.Tipo.Should().Be(TipoBackupEnum.PreRestauracion);
        registros.Should().NotContain(r => r.Estado == EstadoBackupEnum.EnCurso);

        var restauraciones = await contexto.RegistrosRestauracion.AsNoTracking().ToListAsync();
        var registro = restauraciones.Should().ContainSingle().Subject;
        registro.Referencia.Should().Be(resultado.ReferenciaRestauracion);
        registro.Origen.Should().Be(OrigenRestauracionEnum.Aplicacion);
        registro.IdUsuario.Should().Be(IdGerente);
        registro.NombreUsuario.Should().Be(NombreGerente);
        registro.ReferenciaCopia.Should().Be(copia.Referencia);
        registro.ReferenciaCopiaPrevia.Should().Be(resultado.ReferenciaCopiaPrevia);
        registro.BaseAnterior.Should().Be(resultado.BaseAnterior);
    }

    [Fact]
    public async Task RestaurarDesdeArchivoAsync_CredencialDeGerenteDeLaCopia_RestauraConOrigenConsola()
    {
        // Arrange
        var copia = await PrepararCopiaConDatosAYCambiarABAsync();

        // Act
        var resultado = await RestaurarDesdeArchivoAsync(copia.RutaArchivo);

        // Assert
        (await CategoriasDeAsync(Vigente)).Should().ContainSingle().Which.Should().Be("Datos A");
        (await CategoriasDeAsync(resultado.BaseAnterior!)).Should().BeEquivalentTo("Datos A", "Datos B");
        (await ExisteBaseAsync($"{Vigente}_Restaurando")).Should().BeFalse();
        resultado.Advertencias[0].Should().Be(ResultadoRestauracionDto.AvisoConciliacionArca);

        await using var contexto = ContextoDe(CadenaVigente);
        var gerenteEnLaCopia = await contexto.Usuarios.AsNoTracking().SingleAsync(u => u.NombreUsuario == NombreGerente);
        var registro = await contexto.RegistrosRestauracion.AsNoTracking().SingleAsync();
        registro.Origen.Should().Be(OrigenRestauracionEnum.Consola);
        registro.IdUsuario.Should().Be(gerenteEnLaCopia.Id);
        registro.ReferenciaCopia.Should().Be(copia.Referencia);
        registro.ReferenciaCopiaPrevia.Should().Be(resultado.ReferenciaCopiaPrevia);
        registro.BaseAnterior.Should().Be(resultado.BaseAnterior);
    }

    // ───────────────────── Control dual (D-30, D-31) ─────────────────────

    private const string NombreAdministrador = "soporte";

    /// <summary>
    /// Da de alta en la vigente un Administrador con contraseña propia y hash BCrypt real.
    /// </summary>
    private async Task<int> CrearAdministradorAsync()
    {
        await using var scope = Servicios.CreateAsyncScope();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

        await using var contexto = ContextoDe(CadenaVigente);
        var administrador = Usuario.Crear(
            NombreAdministrador, "Sara", "Ruiz", hasher.HashPassword("provisoria"), RolUsuarioEnum.Administrador, null);
        administrador.CambiarPasswordPropia(hasher.HashPassword(ClaveAdministrador));
        contexto.Usuarios.Add(administrador);
        await contexto.SaveChangesAsync();
        return administrador.Id;
    }

    [Fact]
    public async Task RestaurarConAutorizacionDeGerenteAsync_PasswordIncorrecta_PersisteElIntentoEnLaBase()
    {
        // Arrange
        await PrepararBaseConGerenteAsync();
        var idAdministrador = await CrearAdministradorAsync();
        var copia = await CrearBackupManualAsync();

        // Act
        var act = () => EnScopeAsync(sp => sp.GetRequiredService<IRestauracionService>()
            .RestaurarConAutorizacionDeGerenteAsync(
                idAdministrador, ClaveAdministrador, new CredencialAutorizanteDto(NombreGerente, "ClaveIncorrecta1!"), copia.Referencia));

        // Assert: con un contexto nuevo se comprueba que el contador quedó guardado en la base, no solo en memoria.
        await act.Should().ThrowAsync<CredencialesInvalidasException>();
        await using var contexto = ContextoDe(CadenaVigente);
        var administrador = await contexto.Usuarios.AsNoTracking().SingleAsync(u => u.Id == idAdministrador);
        administrador.IntentosAutorizacionFallidos.Should().Be(1);
    }

    [Fact]
    public async Task RestaurarConAutorizacionDeGerenteAsync_CredencialValida_RegistraOperadorYAutorizante()
    {
        // Arrange
        await PrepararBaseConGerenteAsync();
        var idAdministrador = await CrearAdministradorAsync();
        var copia = await CrearBackupManualAsync();
        await AgregarCategoriaAsync(CadenaVigente, "Datos B");

        // Act
        var resultado = await EnScopeAsync(sp => sp.GetRequiredService<IRestauracionService>()
            .RestaurarConAutorizacionDeGerenteAsync(
                idAdministrador, ClaveAdministrador, new CredencialAutorizanteDto(NombreGerente, ClaveGerente), copia.Referencia));

        // Assert: en la base restaurada queda el Gerente que autorizó y el Administrador que ejecutó.
        await using var contexto = ContextoDe(CadenaVigente);
        var registro = await contexto.RegistrosRestauracion.AsNoTracking()
            .SingleAsync(r => r.Referencia == resultado.ReferenciaRestauracion);
        registro.IdUsuario.Should().Be(IdGerente);
        registro.NombreUsuario.Should().Be(NombreGerente);
        registro.IdOperador.Should().Be(idAdministrador);
        registro.NombreOperador.Should().Be(NombreAdministrador);
    }

    private sealed record FilaDeAuditoria(string Nombre, int? IdUsuario, byte Resultado, byte Tipo, string? Detalle);

    private async Task<List<FilaDeAuditoria>> AuditoriaDeLaVigenteAsync()
    {
        SqlConnection.ClearAllPools();
        var filas = new List<FilaDeAuditoria>();
        await using var conexion = new SqlConnection(CadenaVigente);
        await conexion.OpenAsync();
        await using var comando = conexion.CreateCommand();
        comando.CommandText = "SELECT nombre_usuario, id_usuario, resultado, tipo_evento, detalle FROM dbo.AUDITORIA_ACCESOS ORDER BY id_auditoria";
        await using var lector = await comando.ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            filas.Add(new FilaDeAuditoria(
                lector.GetString(0),
                lector.IsDBNull(1) ? null : lector.GetInt32(1),
                lector.GetByte(2),
                lector.GetByte(3),
                lector.IsDBNull(4) ? null : lector.GetString(4)));
        }

        return filas;
    }

    private async Task RegistrarLoginAsync(string nombreUsuario)
    {
        await EnScopeAsync(async sp =>
        {
            await sp.GetRequiredService<IRegistroAccesosService>().RegistrarIntentoAsync(nombreUsuario, IdGerente, credencialesValidas: true);
            return 0;
        });
    }

    private Task<ResultadoRestauracionDto> RestaurarAutorizadoAsync(int idAdministrador, Guid referenciaCopia)
    {
        return EnScopeAsync(sp => sp.GetRequiredService<IRestauracionService>()
            .RestaurarConAutorizacionDeGerenteAsync(
                idAdministrador, ClaveAdministrador, new CredencialAutorizanteDto(NombreGerente, ClaveGerente), referenciaCopia));
    }

    [Fact]
    public async Task RestaurarConAutorizacionDeGerenteAsync_CredencialValida_ConservaLaAuditoriaDeLaVigente()
    {
        // Arrange: un login que la copia ya contiene y otro posterior a la copia, que solo existe en la vigente.
        await PrepararBaseConGerenteAsync();
        var idAdministrador = await CrearAdministradorAsync();
        await RegistrarLoginAsync("login-previo");
        var copia = await CrearBackupManualAsync();
        await RegistrarLoginAsync("login-posterior");

        // Act
        await RestaurarAutorizadoAsync(idAdministrador, copia.Referencia);

        // Assert: la auditoría sobrevive al restore y el hecho del propio restore quedó registrado.
        var filas = await AuditoriaDeLaVigenteAsync();
        filas.Should().ContainSingle(f => f.Nombre == "login-previo");

        var posterior = filas.Should().ContainSingle(f => f.Nombre == "login-posterior").Subject;
        posterior.IdUsuario.Should().BeNull("el Id de usuario puede ser otra persona en la base restaurada");
        posterior.Tipo.Should().Be((byte)TipoEventoAccesoEnum.InicioSesion);

        var autorizacion = filas.Should().ContainSingle(f => f.Tipo == (byte)TipoEventoAccesoEnum.AutorizacionRestauracion).Subject;
        autorizacion.Nombre.Should().Be(NombreAdministrador);
        autorizacion.IdUsuario.Should().BeNull();
        autorizacion.Resultado.Should().Be((byte)ResultadoEventoAccesoEnum.Aceptado);
        autorizacion.Detalle.Should().Be($"Gerente: {NombreGerente}");
    }

    [Fact]
    public async Task RestaurarConAutorizacionDeGerenteAsync_SegundoRestore_NoDuplicaLaAuditoria()
    {
        // Arrange
        await PrepararBaseConGerenteAsync();
        var idAdministrador = await CrearAdministradorAsync();
        await RegistrarLoginAsync("login-previo");
        var copia = await CrearBackupManualAsync();
        await RegistrarLoginAsync("login-posterior");
        await RestaurarAutorizadoAsync(idAdministrador, copia.Referencia);

        // Act: se restaura la misma copia otra vez, ahora sobre la base ya restaurada.
        await RestaurarAutorizadoAsync(idAdministrador, copia.Referencia);

        // Assert: cada hecho figura una sola vez; hay una autorización Aceptada por restore.
        var filas = await AuditoriaDeLaVigenteAsync();
        filas.Count(f => f.Nombre == "login-previo").Should().Be(1);
        filas.Count(f => f.Nombre == "login-posterior").Should().Be(1);
        filas.Count(f => f.Tipo == (byte)TipoEventoAccesoEnum.AutorizacionRestauracion).Should().Be(2);
    }
}
