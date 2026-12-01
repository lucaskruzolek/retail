using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Retail.Infrastructure.ExternalServices.ArcaSdk;

/// <summary>Lanzador real: ejecuta <c>node.exe sidecar.bundle.js</c> sin ventana y con la salida redirigida.</summary>
internal sealed class LanzadorSidecarProceso : ILanzadorSidecar, IDisposable
{
    private readonly object _candado = new();
    private TrabajoWindows? _trabajo;
    private bool _trabajoIntentado;

    public IProcesoSidecar Iniciar(string rutaNode, string rutaSidecar, int puerto, Action<string> alSalida, Action<string> alError)
    {
        var informacion = new ProcessStartInfo(rutaNode)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(rutaSidecar) ?? AppContext.BaseDirectory
        };
        informacion.ArgumentList.Add(rutaSidecar);
        informacion.Environment["PORT"] = puerto.ToString(CultureInfo.InvariantCulture);
        informacion.Environment["SIDECAR_HOST"] = "127.0.0.1";

        var proceso = new Process { StartInfo = informacion };
        proceso.OutputDataReceived += (_, e) => ReenviarLinea(e.Data, alSalida);
        proceso.ErrorDataReceived += (_, e) => ReenviarLinea(e.Data, alError);

        if (!proceso.Start())
        {
            proceso.Dispose();
            throw new InvalidOperationException("El sistema operativo no inició el proceso del sidecar.");
        }

        AsignarAlTrabajo(proceso, alError);
        proceso.BeginOutputReadLine();
        proceso.BeginErrorReadLine();
        return new ProcesoLanzado(proceso);
    }

    /// <summary>Libera el Job Object: Windows termina los procesos que aún contenga (FE-41).</summary>
    public void Dispose()
    {
        lock (_candado)
        {
            _trabajo?.Dispose();
            _trabajo = null;
        }
    }

    /// <summary>
    /// Mete el <c>node</c> recién lanzado en el Job Object compartido (FE-41). Si no se puede, el sidecar sirve igual:
    /// solo pierde la limpieza automática si Retail muere de golpe, y se avisa por el canal de errores.
    /// </summary>
    private void AsignarAlTrabajo(Process proceso, Action<string> alError)
    {
        try
        {
            ObtenerTrabajo().Asignar(proceso);
        }
        catch (Exception ex)
        {
            alError("No se pudo asignar el sidecar al Job Object de Windows; si Retail se cierra de golpe podría quedar huérfano: " + ex.Message);
        }
    }

    /// <summary>Crea el job una sola vez (perezosamente) y lo conserva mientras viva el lanzador, o sea, mientras viva Retail.</summary>
    private TrabajoWindows ObtenerTrabajo()
    {
        lock (_candado)
        {
            if (_trabajo is null && _trabajoIntentado)
            {
                throw new InvalidOperationException("El Job Object no está disponible.");
            }

            _trabajoIntentado = true;
            _trabajo ??= new TrabajoWindows();
            return _trabajo;
        }
    }

    private static void ReenviarLinea(string? linea, Action<string> destino)
    {
        if (!string.IsNullOrWhiteSpace(linea))
        {
            destino(linea);
        }
    }

    private sealed class ProcesoLanzado : IProcesoSidecar
    {
        private readonly Process _proceso;

        public ProcesoLanzado(Process proceso)
        {
            _proceso = proceso;
        }

        public bool HaTerminado => _proceso.HasExited;

        public int? CodigoSalida => _proceso.HasExited ? _proceso.ExitCode : null;

        public void Detener()
        {
            if (!_proceso.HasExited)
            {
                _proceso.Kill(entireProcessTree: true);
                _proceso.WaitForExit(5000);
            }
        }

        public void Dispose()
        {
            _proceso.Dispose();
        }
    }
}
