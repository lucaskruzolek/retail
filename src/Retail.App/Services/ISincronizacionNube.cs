namespace Retail.App.Services;

/// <summary>
/// Trae a Retail las listas y los presupuestos creados en la nube, sin demorar la pantalla que lo pide. Los avisos de lo
/// importado y lo rechazado los muestra el propio servicio.
/// </summary>
public interface ISincronizacionNube
{
    /// <summary>Falso si esta PC no tiene acceso a la nube: ve solo lo que ya está en la base de Retail.</summary>
    bool EstaConfigurada { get; }

    /// <summary>
    /// Importa lo pendiente. Nunca lanza por falta de conexión. Si ya hay una importación en curso, espera a esa.
    /// </summary>
    /// <param name="avisarSinConexion">Muestra un aviso si no hay conexión: solo cuando el usuario pidió actualizar.</param>
    Task<EstadoSincronizacionNubeEnum> SincronizarAsync(bool avisarSinConexion = false);
}
