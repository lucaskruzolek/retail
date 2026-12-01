using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Retail.Infrastructure.ExternalServices.ArcaSdk;

/// <summary>Lanzador real: ejecuta <c>node.exe sidecar.bundle.js</c> sin ventana y con la salida redirigida.</summary>
internal sealed class LanzadorSidecarProceso : ILanzadorSidecar
{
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

        proceso.BeginOutputReadLine();
        proceso.BeginErrorReadLine();
        return new ProcesoLanzado(proceso);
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
