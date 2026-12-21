using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Retail.Application.Exceptions;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Infrastructure.IntegrationTests.TestData;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Backups;

/// <summary>
/// Restauración de punta a punta (ver <see cref="RestauracionIntegracionBase"/>): copias fuera del directorio de
/// respaldos (B-3), fallas que no tocan la base vigente, restauraciones repetidas y PC nueva sin base vigente.
/// </summary>
public sealed class RestauracionArchivosYFallasIntegracionTests : RestauracionIntegracionBase
{
    // ───────────────────── B-3: copias fuera del directorio de respaldos ─────────────────────

    /// <summary>
    /// Lleva el .bak y su manifiesto a una carpeta sin permisos para el motor, como si el Gerente los hubiera bajado a
    /// Descargas desde un pendrive. Se COPIA y se borra el original en lugar de mover: un <c>File.Move</c> en el mismo
    /// volumen conserva la lista de acceso del archivo (con el permiso del motor, heredado del directorio de respaldos) y el
    /// motor podría leerlo igual; un archivo nuevo hereda los permisos de la carpeta externa, como en la vida real.
    /// </summary>
    private string MoverACarpetaExterna(string rutaBak)
    {
        Directory.CreateDirectory(Externa);
        var destino = Path.Combine(Externa, Path.GetFileName(rutaBak));
        File.Copy(rutaBak, destino);
        File.Copy(Path.ChangeExtension(rutaBak, ".json"), Path.ChangeExtension(destino, ".json"));
        File.Delete(rutaBak);
        File.Delete(Path.ChangeExtension(rutaBak, ".json"));
        return destino;
    }

    [Fact]
    public async Task RestaurarDesdeArchivoAsync_CopiaEnCarpetaSinPermisosParaElMotor_LaCopiaAlDirectorioYRestaura()
    {
        // Arrange: el motor (otra cuenta de Windows) no puede leer la carpeta externa.
        var copia = await PrepararCopiaConDatosAYCambiarABAsync();
        var externa = MoverACarpetaExterna(copia.RutaArchivo);

        // Control negativo: sin la preparación, el motor realmente no puede leer esa carpeta. Si pudiera (otra cuenta de
        // servicio, otra configuración de la PC), esta prueba no demostraría nada y debe avisarlo en lugar de pasar en falso.
        await using (var master = new SqlConnection(CadenaDe("master")))
        {
            await master.OpenAsync();
            await using var verificacion = master.CreateCommand();
            verificacion.CommandText = "RESTORE VERIFYONLY FROM DISK = @ruta;";
            verificacion.Parameters.AddWithValue("@ruta", externa);

            var directa = () => verificacion.ExecuteNonQueryAsync();

            (await directa.Should().ThrowAsync<SqlException>("el motor corre con otra cuenta que no tiene permiso sobre la carpeta externa"))
                .Which.Message.Should().MatchRegex(@"\b5\(", "5 es ERROR_ACCESS_DENIED de Windows; el texto que lo rodea depende del idioma");
        }

        // Act
        var resultado = await RestaurarDesdeArchivoAsync(externa);

        // Assert: se restauró desde la copia hecha en el directorio, y esa ruta quedó en la auditoría.
        (await CategoriasDeAsync(Vigente)).Should().ContainSingle().Which.Should().Be("Datos A");
        File.Exists(copia.RutaArchivo).Should().BeTrue("el .bak se copió al directorio de respaldos");
        File.Exists(Path.ChangeExtension(copia.RutaArchivo, ".json")).Should().BeTrue();
        File.Exists(externa).Should().BeTrue("el original no se toca");

        await using var contexto = ContextoDe(CadenaVigente);
        var registro = await contexto.RegistrosRestauracion.AsNoTracking().SingleAsync(r => r.Referencia == resultado.ReferenciaRestauracion);
        registro.RutaArchivo.Should().Be(copia.RutaArchivo);
    }

    [Fact]
    public async Task RestaurarDesdeArchivoAsync_MismoNombreConOtroContenidoEnElDirectorio_RestauraDesdeUnaCopiaConSufijo()
    {
        // Arrange: en el directorio hay otro archivo con el mismo nombre; la copia externa es la buena.
        var copia = await PrepararCopiaConDatosAYCambiarABAsync();
        Directory.CreateDirectory(Externa);
        var externa = Path.Combine(Externa, Path.GetFileName(copia.RutaArchivo));
        File.Copy(copia.RutaArchivo, externa);
        File.Copy(Path.ChangeExtension(copia.RutaArchivo, ".json"), Path.ChangeExtension(externa, ".json"));
        CorromperArchivo(copia.RutaArchivo);

        // Act
        var resultado = await RestaurarDesdeArchivoAsync(externa);

        // Assert
        (await CategoriasDeAsync(Vigente)).Should().ContainSingle().Which.Should().Be("Datos A");
        var conSufijo = Path.Combine(Directorio, $"{Path.GetFileNameWithoutExtension(copia.RutaArchivo)}_2.bak");
        File.Exists(conSufijo).Should().BeTrue();
        File.Exists(Path.ChangeExtension(conSufijo, ".json")).Should().BeTrue();

        await using var contexto = ContextoDe(CadenaVigente);
        var registro = await contexto.RegistrosRestauracion.AsNoTracking().SingleAsync(r => r.Referencia == resultado.ReferenciaRestauracion);
        registro.RutaArchivo.Should().Be(conSufijo);
    }

    [Fact]
    public async Task RestaurarDesdeArchivoAsync_CopiaYaEnElDirectorio_NoLaDuplica()
    {
        // Arrange
        var copia = await PrepararCopiaConDatosAYCambiarABAsync();
        var antes = Directory.GetFiles(Directorio, "*.bak").Length;

        // Act
        var resultado = await RestaurarDesdeArchivoAsync(copia.RutaArchivo);

        // Assert: solo se sumó la copia previa a la restauración, ningún duplicado de la elegida.
        Directory.GetFiles(Directorio, "*_2.bak").Should().BeEmpty();
        Directory.GetFiles(Directorio, "*.bak").Length.Should().Be(antes + 1);

        await using var contexto = ContextoDe(CadenaVigente);
        var registro = await contexto.RegistrosRestauracion.AsNoTracking().SingleAsync(r => r.Referencia == resultado.ReferenciaRestauracion);
        registro.RutaArchivo.Should().Be(copia.RutaArchivo);
    }

    // ───────────────────── Fallas: la vigente no se toca ─────────────────────

    [Fact]
    public async Task RestaurarDesdeArchivoAsync_PasswordIncorrectaEnLaCopia_LanzaCredencialesInvalidasYNoToca()
    {
        // Arrange
        var copia = await PrepararCopiaConDatosAYCambiarABAsync();

        // Act
        var act = () => RestaurarDesdeArchivoAsync(copia.RutaArchivo, "ClaveIncorrecta1!");

        // Assert
        await act.Should().ThrowAsync<CredencialesInvalidasException>();
        (await CategoriasDeAsync(Vigente)).Should().BeEquivalentTo("Datos A", "Datos B");
        (await ExisteBaseAsync($"{Vigente}_Restaurando")).Should().BeFalse();
        (await ListarBasesAnterioresAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task RestaurarDesdeArchivoAsync_ArchivoModificadoDespuesDeLaCopia_LanzaRestauracionFallidaYNoToca()
    {
        // Arrange
        var copia = await PrepararCopiaConDatosAYCambiarABAsync();
        CorromperArchivo(copia.RutaArchivo);

        // Act
        var act = () => RestaurarDesdeArchivoAsync(copia.RutaArchivo);

        // Assert: la huella SHA-256 del manifiesto ya no coincide.
        await act.Should().ThrowAsync<RestauracionFallidaException>();
        (await CategoriasDeAsync(Vigente)).Should().BeEquivalentTo("Datos A", "Datos B");
        (await ExisteBaseAsync($"{Vigente}_Restaurando")).Should().BeFalse();
        (await ListarBasesAnterioresAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task RestaurarDesdeHistorialAsync_TurnoDeCajaAbierto_LanzaRestauracionFallidaYNoRestauraNada()
    {
        // Arrange
        var copia = await PrepararCopiaConDatosAYCambiarABAsync();
        await using (var contexto = ContextoDe(CadenaVigente))
        {
            var idTerminal = await TerminalesDePrueba.SembrarAsync(contexto);
            contexto.TurnosCaja.Add(TurnoCaja.Abrir(IdGerente, idTerminal, 1000m));
            await contexto.SaveChangesAsync();
        }

        // Act
        var act = () => RestaurarDesdeHistorialAsync(copia.Referencia);

        // Assert (R-11)
        var excepcion = await act.Should().ThrowAsync<RestauracionFallidaException>();
        excepcion.Which.Message.Should().Contain("turno");
        (await CategoriasDeAsync(Vigente)).Should().BeEquivalentTo("Datos A", "Datos B");
        (await ExisteBaseAsync($"{Vigente}_Restaurando")).Should().BeFalse();
        (await ListarBasesAnterioresAsync()).Should().BeEmpty();
    }

    // ───────────────────── Restauraciones repetidas ─────────────────────

    [Fact]
    public async Task RestaurarDesdeArchivoAsync_DosVecesSeguidas_ConservaSoloLaBaseAnteriorMasReciente()
    {
        // Arrange
        var copia = await PrepararCopiaConDatosAYCambiarABAsync();

        // Act: el nombre de la base anterior tiene resolución de segundos, por eso se espera entre ambas.
        var primera = await RestaurarDesdeArchivoAsync(copia.RutaArchivo);
        await Task.Delay(TimeSpan.FromMilliseconds(1100));
        var segunda = await RestaurarDesdeArchivoAsync(copia.RutaArchivo);

        // Assert (D-20)
        primera.BaseAnterior.Should().NotBe(segunda.BaseAnterior);
        (await ListarBasesAnterioresAsync()).Should().ContainSingle().Which.Should().Be(segunda.BaseAnterior);
        (await ExisteBaseAsync(primera.BaseAnterior!)).Should().BeFalse();
        (await CategoriasDeAsync(Vigente)).Should().ContainSingle().Which.Should().Be("Datos A");

        await using var contexto = ContextoDe(CadenaVigente);
        (await contexto.RegistrosRestauracion.AsNoTracking().CountAsync()).Should().Be(2, "el registro sobrevive a nuevos restores");
    }

    // ───────────────────── PC nueva ─────────────────────

    [Fact]
    public async Task RestaurarDesdeArchivoAsync_SinBaseVigente_RestauraSinCopiaPreviaYAdvierte()
    {
        // Arrange
        var copia = await PrepararCopiaConDatosAYCambiarABAsync();
        await EliminarVigenteAsync();
        (await ExisteBaseAsync(Vigente)).Should().BeFalse();

        // Act
        var resultado = await RestaurarDesdeArchivoAsync(copia.RutaArchivo);

        // Assert (D-26)
        resultado.ReferenciaCopiaPrevia.Should().BeNull();
        resultado.BaseAnterior.Should().BeNull();
        resultado.Advertencias.Should().Contain(a => a.Contains("No existe una base vigente", StringComparison.Ordinal));
        (await ExisteBaseAsync(Vigente)).Should().BeTrue();
        (await ExisteBaseAsync($"{Vigente}_Restaurando")).Should().BeFalse();
        (await ListarBasesAnterioresAsync()).Should().BeEmpty();
        (await CategoriasDeAsync(Vigente)).Should().ContainSingle().Which.Should().Be("Datos A");

        await using var contexto = ContextoDe(CadenaVigente);
        var registro = await contexto.RegistrosRestauracion.AsNoTracking().SingleAsync();
        registro.Origen.Should().Be(OrigenRestauracionEnum.Consola);
        registro.ReferenciaCopiaPrevia.Should().BeNull();
        registro.BaseAnterior.Should().BeNull();
    }
}
