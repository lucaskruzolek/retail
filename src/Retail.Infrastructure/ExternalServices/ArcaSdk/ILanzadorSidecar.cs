namespace Retail.Infrastructure.ExternalServices.ArcaSdk;

/// <summary>
/// Inicia el proceso del sidecar. Existe solo para que las pruebas del servicio de arranque no lancen procesos reales.
/// </summary>
internal interface ILanzadorSidecar
{
    /// <param name="rutaNode">Ruta completa de <c>node.exe</c>.</param>
    /// <param name="rutaSidecar">Ruta completa de <c>sidecar.bundle.js</c>.</param>
    /// <param name="puerto">Puerto en el que debe escuchar (variable de entorno <c>PORT</c> del sidecar).</param>
    /// <param name="alSalida">Recibe cada línea de la salida estándar.</param>
    /// <param name="alError">Recibe cada línea de la salida de error.</param>
    IProcesoSidecar Iniciar(string rutaNode, string rutaSidecar, int puerto, Action<string> alSalida, Action<string> alError);
}

/// <summary>Proceso del sidecar lanzado por la aplicación.</summary>
internal interface IProcesoSidecar : IDisposable
{
    bool HaTerminado { get; }

    int? CodigoSalida { get; }

    /// <summary>Detiene el proceso y sus hijos. No falla si ya terminó.</summary>
    void Detener();
}
