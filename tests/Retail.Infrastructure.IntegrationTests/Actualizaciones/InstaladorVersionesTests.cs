using System.Diagnostics;
using System.IO.Compression;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Retail.Domain.ValueObjects;
using Retail.Infrastructure.Actualizaciones;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Actualizaciones;

/// <summary>
/// Carpetas por versión y junction <c>actual</c> (AU-3) sobre una carpeta temporal.
/// </summary>
public sealed class InstaladorVersionesTests : IDisposable
{
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "retail-inst-" + Guid.NewGuid().ToString("N"));

    public InstaladorVersionesTests()
    {
        Directory.CreateDirectory(_raiz);
    }

    public void Dispose()
    {
        // Se suelta el enlace antes de borrar, para no depender de cómo recorre los junctions el borrado recursivo.
        var actual = Path.Combine(_raiz, "actual");
        if (Directory.Exists(actual))
        {
            Directory.Delete(actual, recursive: false);
        }

        Directory.Delete(_raiz, recursive: true);
    }

    [Fact]
    public void ObtenerVersionActiva_SinRaiz_DevuelveNull()
    {
        var instalador = new InstaladorVersiones((string?)null, NullLogger<InstaladorVersiones>.Instance);

        instalador.ObtenerVersionActiva().Should().BeNull();
        instalador.ObtenerVersionAnterior().Should().BeNull();
    }

    [Fact]
    public async Task OperacionesQueModifican_SinRaiz_LanzanInvalidOperationException()
    {
        var instalador = new InstaladorVersiones((string?)null, NullLogger<InstaladorVersiones>.Instance);
        var version = VersionProducto.Parse("1.0.0");

        await instalador.Invoking(i => i.InstalarAsync(version, "x.zip")).Should().ThrowAsync<InvalidOperationException>();
        instalador.Invoking(i => i.Activar(version)).Should().Throw<InvalidOperationException>();
        instalador.Invoking(i => i.PurgarVersiones(2)).Should().Throw<InvalidOperationException>();
        instalador.Invoking(i => i.ObtenerRutaDescarga(version)).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void InformarProgreso_OtraInstanciaLoLee_YAlTerminarSeBorra()
    {
        var agente = new InstaladorVersiones(_raiz, NullLogger<InstaladorVersiones>.Instance);
        var aplicacion = new InstaladorVersiones(_raiz, NullLogger<InstaladorVersiones>.Instance);

        agente.InformarProgreso("42 % · Descargando");
        aplicacion.LeerProgreso().Should().Be("42 % · Descargando");

        agente.InformarProgreso(null);
        aplicacion.LeerProgreso().Should().BeNull();
    }

    [Fact]
    public void DeducirRaiz_CorriendoDesdeActual_DevuelveElPadre()
    {
        InstaladorVersiones.DeducirRaiz(null, @"C:\Retail POS\actual\").Should().Be(@"C:\Retail POS");
    }

    [Fact]
    public void DeducirRaiz_CorriendoDesdeVersionesX_DevuelveElAbuelo()
    {
        InstaladorVersiones.DeducirRaiz("", @"C:\Retail POS\versiones\1.3.0\").Should().Be(@"C:\Retail POS");
    }

    [Fact]
    public void DeducirRaiz_InstalacionPlana_DevuelveNull()
    {
        InstaladorVersiones.DeducirRaiz(null, @"C:\Retail POS\").Should().BeNull();
    }

    [Fact]
    public void DeducirRaiz_ConRutaConfigurada_LaUsaTalCual()
    {
        InstaladorVersiones.DeducirRaiz(@"D:\Otra", @"C:\Retail POS\actual\").Should().Be(@"D:\Otra");
    }

    [Fact]
    public void ObtenerRutaDescarga_Version_DevuelveElZipDentroDeDescargasYCreaLaCarpeta()
    {
        var ruta = CrearInstalador().ObtenerRutaDescarga(VersionProducto.Parse("1.3.0"));

        ruta.Should().Be(Path.Combine(_raiz, "descargas", "Retail-POS-1.3.0.zip"));
        Directory.Exists(Path.Combine(_raiz, "descargas")).Should().BeTrue();
    }

    [Fact]
    public async Task InstalarAsync_ZipValido_ExtraeEnLaCarpetaDeLaVersionYBorraElZip()
    {
        var instalador = CrearInstalador();
        var version = VersionProducto.Parse("1.3.0");
        var zip = CrearZip(instalador, version, "contenido 1.3.0");

        await instalador.InstalarAsync(version, zip);

        File.ReadAllText(Path.Combine(_raiz, "versiones", "1.3.0", "version.txt")).Should().Be("contenido 1.3.0");
        File.Exists(zip).Should().BeFalse();
        Directory.GetDirectories(Path.Combine(_raiz, "versiones")).Should().HaveCount(1, "no debe quedar la carpeta provisional");
    }

    [Fact]
    public async Task InstalarAsync_VersionYaInstaladaQueNoEsLaActiva_LaReemplaza()
    {
        var instalador = CrearInstalador();
        var version = VersionProducto.Parse("1.3.0");
        await InstalarAsync(instalador, version, "viejo");

        await InstalarAsync(instalador, version, "nuevo");

        File.ReadAllText(Path.Combine(_raiz, "versiones", "1.3.0", "version.txt")).Should().Be("nuevo");
    }

    [Fact]
    public async Task InstalarAsync_SobreLaVersionActiva_LanzaYNoLaTocaNiBorraElZip()
    {
        var instalador = CrearInstalador();
        var version = VersionProducto.Parse("1.3.0");
        await InstalarAsync(instalador, version, "original");
        instalador.Activar(version);
        var zip = CrearZip(instalador, version, "otro");

        var accion = () => instalador.InstalarAsync(version, zip);

        await accion.Should().ThrowAsync<InvalidOperationException>();
        File.ReadAllText(Path.Combine(_raiz, "actual", "version.txt")).Should().Be("original");
    }

    [Fact]
    public async Task InstalarAsync_ZipQueEscapaDeLaCarpeta_LanzaYNoDejaRestos()
    {
        var instalador = CrearInstalador();
        var version = VersionProducto.Parse("1.3.0");
        var zip = instalador.ObtenerRutaDescarga(version);
        using (var archivo = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            var entrada = archivo.CreateEntry("../../fuera.txt");
            await using var flujo = entrada.Open();
            await flujo.WriteAsync("x"u8.ToArray());
        }

        var accion = () => instalador.InstalarAsync(version, zip);

        await accion.Should().ThrowAsync<IOException>();
        File.Exists(Path.Combine(_raiz, "fuera.txt")).Should().BeFalse();
        Directory.GetDirectories(Path.Combine(_raiz, "versiones")).Should().BeEmpty();
    }

    [Fact]
    public async Task Activar_VersionInstalada_ActualApuntaAEllaYObtenerVersionActivaLaDevuelve()
    {
        var instalador = CrearInstalador();
        await InstalarAsync(instalador, VersionProducto.Parse("1.3.0"), "uno tres");

        instalador.Activar(VersionProducto.Parse("1.3.0"));

        instalador.ObtenerVersionActiva().Should().Be(VersionProducto.Parse("1.3.0"));
        File.ReadAllText(Path.Combine(_raiz, "actual", "version.txt")).Should().Be("uno tres");
        Directory.Exists(Path.Combine(_raiz, "actual.nuevo")).Should().BeFalse();
        Directory.Exists(Path.Combine(_raiz, "actual.viejo")).Should().BeFalse();
    }

    [Fact]
    public async Task Activar_OtraVersion_RedirigeElEnlaceSinTocarLaVersionAnterior()
    {
        var instalador = CrearInstalador();
        await InstalarAsync(instalador, VersionProducto.Parse("1.2.0"), "dos");
        await InstalarAsync(instalador, VersionProducto.Parse("1.3.0"), "tres");
        instalador.Activar(VersionProducto.Parse("1.3.0"));

        instalador.Activar(VersionProducto.Parse("1.2.0"));

        instalador.ObtenerVersionActiva().Should().Be(VersionProducto.Parse("1.2.0"));
        File.ReadAllText(Path.Combine(_raiz, "actual", "version.txt")).Should().Be("dos");
        File.ReadAllText(Path.Combine(_raiz, "versiones", "1.3.0", "version.txt")).Should().Be("tres");
    }

    [Fact]
    public void Activar_VersionNoInstalada_LanzaDirectoryNotFoundException()
    {
        var instalador = CrearInstalador();

        instalador.Invoking(i => i.Activar(VersionProducto.Parse("9.9.9"))).Should().Throw<DirectoryNotFoundException>();
    }

    [Fact]
    public async Task Activar_ActualEsUnaCarpetaComun_LanzaInvalidOperationException()
    {
        var instalador = CrearInstalador();
        await InstalarAsync(instalador, VersionProducto.Parse("1.3.0"), "x");
        Directory.CreateDirectory(Path.Combine(_raiz, "actual"));

        var accion = () => instalador.Activar(VersionProducto.Parse("1.3.0"));

        accion.Should().Throw<InvalidOperationException>();
        Directory.Delete(Path.Combine(_raiz, "actual"));
    }

    [Fact]
    public async Task ObtenerVersionAnterior_HayVariasInstaladas_DevuelveLaMayorPorDebajoDeLaActiva()
    {
        var instalador = CrearInstalador();
        foreach (var texto in new[] { "1.1.0", "1.2.0", "1.10.0", "1.9.0" })
        {
            await InstalarAsync(instalador, VersionProducto.Parse(texto), texto);
        }

        instalador.Activar(VersionProducto.Parse("1.10.0"));

        // Con orden de texto "1.9.0" > "1.10.0": el orden SemVer es el que importa.
        instalador.ObtenerVersionAnterior().Should().Be(VersionProducto.Parse("1.9.0"));
    }

    [Fact]
    public async Task ObtenerVersionAnterior_LaActivaEsLaMasVieja_DevuelveNull()
    {
        var instalador = CrearInstalador();
        await InstalarAsync(instalador, VersionProducto.Parse("1.2.0"), "a");
        await InstalarAsync(instalador, VersionProducto.Parse("1.3.0"), "b");
        instalador.Activar(VersionProducto.Parse("1.2.0"));

        instalador.ObtenerVersionAnterior().Should().BeNull();
    }

    [Fact]
    public async Task PurgarVersiones_ConservaLaActivaYLaMasNuevaYBorraElResto()
    {
        var instalador = CrearInstalador();
        foreach (var texto in new[] { "1.0.0", "1.1.0", "1.2.0", "1.3.0" })
        {
            await InstalarAsync(instalador, VersionProducto.Parse(texto), texto);
        }

        // La activa no es la más nueva (por ejemplo, después de un --revertir).
        instalador.Activar(VersionProducto.Parse("1.1.0"));
        Directory.CreateDirectory(Path.Combine(_raiz, "versiones", ".instalando-1.4.0"));
        File.WriteAllText(instalador.ObtenerRutaDescarga(VersionProducto.Parse("1.4.0")), "zip a medias");

        instalador.PurgarVersiones(2);

        Directory.GetDirectories(Path.Combine(_raiz, "versiones")).Select(Path.GetFileName)
            .Should().BeEquivalentTo("1.1.0", "1.3.0");
        Directory.GetFiles(Path.Combine(_raiz, "descargas")).Should().BeEmpty();
        instalador.ObtenerVersionActiva().Should().Be(VersionProducto.Parse("1.1.0"));
    }

    [Fact]
    public async Task PurgarVersiones_LaActivaEsLaMasNuevaYSeConservaUna_NoBorraLaActiva()
    {
        var instalador = CrearInstalador();
        await InstalarAsync(instalador, VersionProducto.Parse("1.2.0"), "a");
        await InstalarAsync(instalador, VersionProducto.Parse("1.3.0"), "b");
        instalador.Activar(VersionProducto.Parse("1.3.0"));

        instalador.PurgarVersiones(1);

        Directory.GetDirectories(Path.Combine(_raiz, "versiones")).Select(Path.GetFileName).Should().BeEquivalentTo("1.3.0");
    }

    [Fact]
    public async Task Activar_UnArchivoDeLaVersionActualEstaAbiertoPorElEnlace_ElEnlaceSePuedeRedirigir()
    {
        // Riesgo de diseño (AU-3): la app corre desde "actual\" y la actualización redirige "actual" sin cerrar nada. Se abre
        // un archivo a través de la ruta del junction, como lo hace un proceso que cargó un DLL desde allí.
        var instalador = CrearInstalador();
        await InstalarAsync(instalador, VersionProducto.Parse("1.2.0"), "dos");
        await InstalarAsync(instalador, VersionProducto.Parse("1.3.0"), "tres");
        instalador.Activar(VersionProducto.Parse("1.2.0"));
        var abierto = Path.Combine(_raiz, "actual", "version.txt");

        await using (new FileStream(abierto, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            instalador.Activar(VersionProducto.Parse("1.3.0"));

            instalador.ObtenerVersionActiva().Should().Be(VersionProducto.Parse("1.3.0"));
            File.ReadAllText(Path.Combine(_raiz, "actual", "version.txt")).Should().Be("tres");
        }
    }

    [Fact]
    public async Task Activar_UnProcesoRealCorreDesdeActual_ElEnlaceSeRedirigeYLaPurgaNoLanza()
    {
        // Un proceso real lanzado a través de "actual\" (como Retail.App.exe) mantiene su ejecutable abierto en la versión
        // vieja mientras se redirige el enlace.
        var instalador = CrearInstalador();
        await InstalarAsync(instalador, VersionProducto.Parse("1.2.0"), "dos");
        await InstalarAsync(instalador, VersionProducto.Parse("1.3.0"), "tres");
        File.Copy(RutaPing(), Path.Combine(_raiz, "versiones", "1.2.0", "espera.exe"));
        instalador.Activar(VersionProducto.Parse("1.2.0"));

        using var proceso = Process.Start(new ProcessStartInfo(Path.Combine(_raiz, "actual", "espera.exe"), "-n 8 127.0.0.1")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true
        })!;

        try
        {
            instalador.Activar(VersionProducto.Parse("1.3.0"));
            instalador.ObtenerVersionActiva().Should().Be(VersionProducto.Parse("1.3.0"));
            proceso.HasExited.Should().BeFalse("el proceso debe seguir corriendo durante el cambio de enlace");

            // La versión vieja está en uso: la purga lo registra y sigue, no propaga.
            instalador.Invoking(i => i.PurgarVersiones(1)).Should().NotThrow();
        }
        finally
        {
            proceso.Kill(entireProcessTree: true);
            await proceso.WaitForExitAsync();
        }
    }

    [Fact]
    public async Task EjecutarCliAsync_ElProcesoTerminaBien_DevuelveSuCodigoDeSalida()
    {
        var instalador = CrearInstalador();
        await InstalarAsync(instalador, VersionProducto.Parse("1.3.0"), "x");
        File.Copy(RutaPing(), Path.Combine(_raiz, "versiones", "1.3.0", "Retail.Cli.exe"));

        var codigo = await instalador.EjecutarCliAsync(VersionProducto.Parse("1.3.0"), "-n 1 127.0.0.1");

        codigo.Should().Be(0);
    }

    [Fact]
    public async Task EjecutarCliAsync_ElProcesoTerminaConError_DevuelveCodigoDistintoDeCero()
    {
        var instalador = CrearInstalador();
        await InstalarAsync(instalador, VersionProducto.Parse("1.3.0"), "x");
        File.Copy(RutaPing(), Path.Combine(_raiz, "versiones", "1.3.0", "Retail.Cli.exe"));

        var codigo = await instalador.EjecutarCliAsync(VersionProducto.Parse("1.3.0"), "--argumento-que-no-existe");

        codigo.Should().NotBe(0);
    }

    [Fact]
    public async Task EjecutarCliAsync_PaqueteSinElEjecutable_DevuelveCodigoDistintoDeCero()
    {
        var instalador = CrearInstalador();
        await InstalarAsync(instalador, VersionProducto.Parse("1.3.0"), "x");

        var codigo = await instalador.EjecutarCliAsync(VersionProducto.Parse("1.3.0"), "version");

        codigo.Should().NotBe(0);
    }

    [Fact]
    public async Task EjecutarCliAsync_SeCancela_MataElProcesoYLanzaOperationCanceledException()
    {
        var instalador = CrearInstalador();
        await InstalarAsync(instalador, VersionProducto.Parse("1.3.0"), "x");
        File.Copy(RutaPing(), Path.Combine(_raiz, "versiones", "1.3.0", "Retail.Cli.exe"));
        using var cancelacion = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        var reloj = Stopwatch.StartNew();

        var accion = () => instalador.EjecutarCliAsync(VersionProducto.Parse("1.3.0"), "-n 30 127.0.0.1", cancelacion.Token);

        await accion.Should().ThrowAsync<OperationCanceledException>();
        reloj.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));
    }

    private static string RutaPing() => Path.Combine(Environment.SystemDirectory, "PING.EXE");

    private InstaladorVersiones CrearInstalador() => new(_raiz, NullLogger<InstaladorVersiones>.Instance);

    private static string CrearZip(InstaladorVersiones instalador, VersionProducto version, string contenido)
    {
        var zip = instalador.ObtenerRutaDescarga(version);
        using var archivo = ZipFile.Open(zip, ZipArchiveMode.Create);
        var entrada = archivo.CreateEntry("version.txt");
        using var escritor = new StreamWriter(entrada.Open());
        escritor.Write(contenido);
        return zip;
    }

    private static async Task InstalarAsync(InstaladorVersiones instalador, VersionProducto version, string contenido)
    {
        await instalador.InstalarAsync(version, CrearZip(instalador, version, contenido));
    }
}
