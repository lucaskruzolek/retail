using System.Diagnostics;
using System.IO.Compression;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Domain.ValueObjects;

namespace Retail.Infrastructure.Actualizaciones;

/// <summary>
/// Administra el disco de la instalación: una carpeta por versión (<c>versiones\1.3.0</c>) y un <i>junction</i>
/// <c>actual</c> que apunta a la vigente (AU-3). Cambiar de versión es redirigir el enlace; volver atrás, redirigirlo de
/// nuevo.
/// </summary>
/// <remarks>
/// <para>
/// Se usa un <i>junction</i> y no un enlace simbólico porque crearlo no requiere privilegios especiales
/// (<c>Directory.CreateSymbolicLink</c> sí los pide fuera del modo desarrollador). .NET no crea junctions, así que se
/// delega en <c>mklink /J</c> de <c>cmd.exe</c>.
/// </para>
/// <para>
/// Sin raíz (instalación plana o desarrollo: <c>dotnet run</c>) la clase no hace nada: <see cref="ObtenerVersionActiva"/>
/// devuelve <c>null</c> y toda operación que modifica el disco lanza <see cref="InvalidOperationException"/>.
/// </para>
/// </remarks>
public sealed class InstaladorVersiones : IInstaladorVersiones
{
    private const string CarpetaVersiones = "versiones";
    private const string CarpetaDescargas = "descargas";
    private const string NombreEnlace = "actual";
    private const string PrefijoInstalando = ".instalando-";
    private const string EjecutableCli = "Retail.Cli.exe";

    // En "descargas": convertir-instalacion.ps1 no toca esa carpeta, y los usuarios pueden leerla pero no escribirla.
    private const string ArchivoProgreso = "progreso.txt";

    private readonly string? _raiz;
    private readonly ILogger<InstaladorVersiones> _logger;

    public InstaladorVersiones(IOptions<ActualizacionesSettings> opciones, ILogger<InstaladorVersiones> logger)
        : this(DeducirRaiz(opciones?.Value.RutaInstalacion, AppContext.BaseDirectory), logger)
    {
    }

    /// <summary>
    /// Permite fijar la raíz (las pruebas usan una carpeta temporal). <c>null</c>: instalación sin formato por versión.
    /// </summary>
    internal InstaladorVersiones(string? raiz, ILogger<InstaladorVersiones> logger)
    {
        _raiz = raiz;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    private string RutaVersiones => Path.Combine(ExigirRaiz(), CarpetaVersiones);

    private string RutaEnlace => Path.Combine(ExigirRaiz(), NombreEnlace);

    /// <summary>
    /// Raíz de la instalación: la configurada o, si no hay, la deducida de la carpeta del ejecutable. Corriendo desde
    /// <c>actual\</c> la raíz es su padre; desde <c>versiones\X\</c>, el abuelo; en cualquier otro lugar no hay raíz.
    /// </summary>
    internal static string? DeducirRaiz(string? rutaConfigurada, string directorioBase)
    {
        if (!string.IsNullOrWhiteSpace(rutaConfigurada))
        {
            return Path.GetFullPath(rutaConfigurada);
        }

        var carpeta = new DirectoryInfo(Path.TrimEndingDirectorySeparator(directorioBase));

        if (string.Equals(carpeta.Name, NombreEnlace, StringComparison.OrdinalIgnoreCase))
        {
            return carpeta.Parent?.FullName;
        }

        if (string.Equals(carpeta.Parent?.Name, CarpetaVersiones, StringComparison.OrdinalIgnoreCase))
        {
            return carpeta.Parent!.Parent?.FullName;
        }

        return null;
    }

    public VersionProducto? ObtenerVersionActiva()
    {
        if (_raiz is null)
        {
            return null;
        }

        var enlace = new DirectoryInfo(RutaEnlace);
        var destino = enlace.Exists ? enlace.LinkTarget : null;
        if (destino is null)
        {
            return null;
        }

        // Los junctions pueden informar el destino con el prefijo de espacio de nombres del NT.
        destino = Path.TrimEndingDirectorySeparator(destino.StartsWith(@"\??\", StringComparison.Ordinal) ? destino[4..] : destino);

        return VersionProducto.TryParse(Path.GetFileName(destino), out var version) ? version : null;
    }

    public VersionProducto? ObtenerVersionAnterior()
    {
        var activa = ObtenerVersionActiva();
        if (activa is null)
        {
            return null;
        }

        return ListarVersionesInstaladas()
            .Where(v => v < activa)
            .OrderByDescending(v => v)
            .FirstOrDefault();
    }

    public bool EstaInstalada(VersionProducto version)
    {
        ArgumentNullException.ThrowIfNull(version);

        // InstalarAsync renombra la carpeta recién al terminar de extraer: si existe, está completa.
        return Directory.Exists(RutaVersion(version));
    }

    public string ObtenerRutaDescarga(VersionProducto version)
    {
        ArgumentNullException.ThrowIfNull(version);

        var carpeta = Path.Combine(ExigirRaiz(), CarpetaDescargas);
        Directory.CreateDirectory(carpeta);
        return Path.Combine(carpeta, $"Retail-POS-{version}.zip");
    }

    public async Task InstalarAsync(VersionProducto version, string rutaZip, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(version);
        ArgumentException.ThrowIfNullOrWhiteSpace(rutaZip);

        var destino = RutaVersion(version);
        var temporal = Path.Combine(RutaVersiones, PrefijoInstalando + version);

        // Reemplazar la versión en uso dejaría al enlace apuntando a archivos a medio borrar.
        if (version == ObtenerVersionActiva())
        {
            throw new InvalidOperationException($"La versión {version} es la activa: no se puede reinstalar debajo de la aplicación.");
        }

        await Task.Run(
            () =>
            {
                Directory.CreateDirectory(RutaVersiones);
                BorrarCarpeta(temporal);

                try
                {
                    // ExtractToDirectory rechaza las entradas cuya ruta escapa de la carpeta de destino ("..\..\x").
                    ZipFile.ExtractToDirectory(rutaZip, temporal);
                    cancellationToken.ThrowIfCancellationRequested();

                    // Se extrae a un nombre provisional y se renombra al final: una instalación interrumpida nunca deja
                    // una carpeta de versión incompleta que parezca válida.
                    BorrarCarpeta(destino);
                    Directory.Move(temporal, destino);
                }
                catch
                {
                    BorrarCarpetaSilenciosa(temporal);
                    throw;
                }
            },
            cancellationToken);

        BorrarArchivoSilencioso(rutaZip);
        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("Versión {Version} instalada en {Carpeta}.", version, destino);
        }
    }

    public void Activar(VersionProducto version)
    {
        ArgumentNullException.ThrowIfNull(version);

        var destino = RutaVersion(version);
        if (!Directory.Exists(destino))
        {
            throw new DirectoryNotFoundException($"La versión {version} no está instalada en {destino}.");
        }

        var actual = RutaEnlace;
        var nuevo = actual + ".nuevo";
        var viejo = actual + ".viejo";

        if (Directory.Exists(actual) && new DirectoryInfo(actual).LinkTarget is null)
        {
            throw new InvalidOperationException(
                $"'{actual}' es una carpeta común y no un enlace: la instalación no se convirtió al formato por versión.");
        }

        // Restos de una activación interrumpida.
        EliminarEnlace(nuevo);
        EliminarEnlace(viejo);

        // Orden que minimiza la ventana sin "actual": lo lento (crear el enlace nuevo, que lanza un proceso, y borrar el
        // viejo) ocurre ANTES y DESPUÉS de los dos renombrados consecutivos. Si crear el enlace falla, "actual" no se
        // tocó. Solo entre los dos Move hay un instante sin "actual", y el rollback lo repone si el segundo falla.
        CrearJunction(nuevo, destino);

        try
        {
            if (Directory.Exists(actual))
            {
                Directory.Move(actual, viejo);
            }

            Directory.Move(nuevo, actual);
        }
        catch
        {
            if (!Directory.Exists(actual) && Directory.Exists(viejo))
            {
                Directory.Move(viejo, actual);
            }

            EliminarEnlace(nuevo);
            throw;
        }

        EliminarEnlace(viejo);
        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("El enlace '{Enlace}' ahora apunta a la versión {Version}.", actual, version);
        }
    }

    public void PurgarVersiones(int cantidadAConservar)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(cantidadAConservar, 1);

        var activa = ObtenerVersionActiva();
        var conservar = new HashSet<VersionProducto>();
        if (activa is not null)
        {
            conservar.Add(activa);
        }

        foreach (var version in ListarVersionesInstaladas().OrderByDescending(v => v))
        {
            if (conservar.Count >= cantidadAConservar)
            {
                break;
            }

            conservar.Add(version);
        }

        foreach (var version in ListarVersionesInstaladas().Where(v => !conservar.Contains(v)))
        {
            BorrarCarpetaSilenciosa(RutaVersion(version));
        }

        if (Directory.Exists(RutaVersiones))
        {
            foreach (var huerfana in Directory.EnumerateDirectories(RutaVersiones, PrefijoInstalando + "*"))
            {
                BorrarCarpetaSilenciosa(huerfana);
            }
        }

        var descargas = Path.Combine(ExigirRaiz(), CarpetaDescargas);
        if (Directory.Exists(descargas))
        {
            foreach (var archivo in Directory.EnumerateFiles(descargas))
            {
                BorrarArchivoSilencioso(archivo);
            }
        }
    }

    public bool HayInstanciasEnEjecucion()
    {
        try
        {
            if (!Mutex.TryOpenExisting(InstanciaRetail.NombreMutex, out var mutex))
            {
                return false;
            }

            mutex.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            // Existe, pero es de otra cuenta y no se puede abrir: Retail está en uso.
            return true;
        }
    }

    public async Task<int> EjecutarCliAsync(VersionProducto version, string argumentos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(version);

        var carpeta = RutaVersion(version);
        var ejecutable = Path.Combine(carpeta, EjecutableCli);
        if (!File.Exists(ejecutable))
        {
            // Un paquete sin Retail.Cli.exe es una falla de la prueba de humo, no una excepción inesperada.
            _logger.LogError("No existe {Ejecutable}: el paquete de la versión {Version} está incompleto.", ejecutable, version);
            return -1;
        }

        using var proceso = new Process
        {
            StartInfo = new ProcessStartInfo(ejecutable, argumentos ?? string.Empty)
            {
                WorkingDirectory = carpeta,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8
            }
        };

        proceso.OutputDataReceived += (_, e) => RegistrarLinea(version, LogLevel.Information, e.Data);
        proceso.ErrorDataReceived += (_, e) => RegistrarLinea(version, LogLevel.Warning, e.Data);

        proceso.Start();
        proceso.BeginOutputReadLine();
        proceso.BeginErrorReadLine();

        try
        {
            await proceso.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try
            {
                proceso.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Ya terminó entre la cancelación y el Kill.
            }

            throw;
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("Retail.Cli {Version} '{Argumentos}' terminó con código {Codigo}.", version, argumentos, proceso.ExitCode);
        }
        return proceso.ExitCode;
    }

    public void InformarProgreso(string? progreso)
    {
        if (RutaProgreso is not { } ruta)
        {
            return;
        }

        if (progreso is null)
        {
            if (File.Exists(ruta))
            {
                BorrarArchivoSilencioso(ruta);
            }

            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
            File.WriteAllText(ruta, progreso);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // La aplicación puede estar leyéndolo: el próximo paso lo vuelve a escribir.
            _logger.LogDebug(ex, "No se pudo informar el progreso.");
        }
    }

    public string? LeerProgreso()
    {
        if (RutaProgreso is not { } ruta || !File.Exists(ruta))
        {
            return null;
        }

        try
        {
            using var archivo = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var lector = new StreamReader(archivo);
            return lector.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "No se pudo leer el progreso.");
            return null;
        }
    }

    private string? RutaProgreso => _raiz is null ? null : Path.Combine(_raiz, CarpetaDescargas, ArchivoProgreso);

    private void RegistrarLinea(VersionProducto version, LogLevel nivel, string? linea)
    {
        if (!string.IsNullOrWhiteSpace(linea))
        {
            if (_logger.IsEnabled(nivel))
            {
                _logger.Log(nivel, "Retail.Cli {Version}: {Linea}", version, linea);
            }
        }
    }

    private string ExigirRaiz() =>
        _raiz ?? throw new InvalidOperationException(
            "La instalación no tiene el formato de carpetas por versión (versiones\\X y actual): ejecute convertir-instalacion.ps1.");

    private string RutaVersion(VersionProducto version) => Path.Combine(RutaVersiones, version.ToString());

    /// <summary>
    /// Versiones de <c>versiones\</c> cuyo nombre de carpeta es una versión válida (se ignoran <c>.instalando-*</c> y
    /// cualquier carpeta ajena).
    /// </summary>
    private List<VersionProducto> ListarVersionesInstaladas()
    {
        var resultado = new List<VersionProducto>();
        if (!Directory.Exists(RutaVersiones))
        {
            return resultado;
        }

        foreach (var carpeta in Directory.EnumerateDirectories(RutaVersiones))
        {
            if (VersionProducto.TryParse(Path.GetFileName(carpeta), out var version) && version is not null)
            {
                resultado.Add(version);
            }
        }

        return resultado;
    }

    private static void CrearJunction(string enlace, string destino)
    {
        var info = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{enlace}\" \"{destino}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        using var proceso = Process.Start(info)
            ?? throw new InvalidOperationException("No se pudo iniciar cmd.exe para crear el enlace.");
        var salida = proceso.StandardOutput.ReadToEnd() + proceso.StandardError.ReadToEnd();
        proceso.WaitForExit();

        if (proceso.ExitCode != 0)
        {
            throw new InvalidOperationException($"No se pudo crear el enlace '{enlace}' -> '{destino}': {salida.Trim()}");
        }
    }

    /// <summary>
    /// Borra un enlace sin tocar su destino: con <c>recursive: false</c>, <see cref="Directory.Delete(string, bool)"/>
    /// elimina el punto de reanálisis y deja intacta la carpeta de la versión.
    /// </summary>
    private static void EliminarEnlace(string ruta)
    {
        if (Directory.Exists(ruta) || File.Exists(ruta))
        {
            Directory.Delete(ruta, recursive: false);
        }
    }

    private static void BorrarCarpeta(string ruta)
    {
        if (Directory.Exists(ruta))
        {
            Directory.Delete(ruta, recursive: true);
        }
    }

    private void BorrarCarpetaSilenciosa(string ruta)
    {
        try
        {
            BorrarCarpeta(ruta);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Un archivo en uso no debe impedir la actualización: queda para la próxima purga.
            _logger.LogWarning(ex, "No se pudo borrar la carpeta {Carpeta}.", ruta);
        }
    }

    private void BorrarArchivoSilencioso(string ruta)
    {
        try
        {
            File.Delete(ruta);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "No se pudo borrar el archivo {Archivo}.", ruta);
        }
    }
}
