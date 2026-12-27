using Retail.Domain.ValueObjects;

namespace Retail.Application.Interfaces.Infrastructure;

/// <summary>
/// Puerto hacia la instalación en disco: una carpeta por versión y un <i>junction</i> <c>actual</c> que apunta a la
/// vigente (AU-3). Lo implementa la Infraestructura; el agente solo decide el orden de los pasos.
/// </summary>
public interface IInstaladorVersiones
{
    /// <summary>
    /// Versión a la que apunta <c>actual</c>; <c>null</c> si la instalación es plana (sin convertir).
    /// </summary>
    VersionProducto? ObtenerVersionActiva();

    /// <summary>
    /// La mayor versión instalada por debajo de la activa.
    /// </summary>
    VersionProducto? ObtenerVersionAnterior();

    /// <summary>
    /// La versión ya está descomprimida en su carpeta, activa o no: no hace falta volver a descargarla.
    /// </summary>
    bool EstaInstalada(VersionProducto version);

    string ObtenerRutaDescarga(VersionProducto version);

    /// <summary>
    /// Descomprime el ZIP en <c>versiones\X</c> sin activarla.
    /// </summary>
    Task InstalarAsync(VersionProducto version, string rutaZip, CancellationToken cancellationToken = default);

    /// <summary>
    /// Redirige el <i>junction</i> <c>actual</c> a la versión indicada.
    /// </summary>
    void Activar(VersionProducto version);

    /// <summary>
    /// Borra las versiones más viejas y conserva las <paramref name="cantidadAConservar"/> mayores. Nunca borra la activa.
    /// </summary>
    void PurgarVersiones(int cantidadAConservar);

    /// <summary>
    /// Retail está abierto en esta PC (<see cref="InstanciaRetail"/>): cambiar de versión debajo de él no es seguro.
    /// </summary>
    bool HayInstanciasEnEjecucion();

    /// <summary>
    /// Ejecuta el <c>Retail.Cli.exe</c> de esa versión con los argumentos dados y devuelve su código de salida.
    /// </summary>
    Task<int> EjecutarCliAsync(VersionProducto version, string argumentos, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deja a la vista de la aplicación en qué paso va el agente de esta PC; <c>null</c> lo borra. Nunca lanza.
    /// </summary>
    void InformarProgreso(string? progreso);

    /// <summary>Lo último que informó el agente de esta PC, o <c>null</c> si no hay nada. Nunca lanza.</summary>
    string? LeerProgreso();
}
