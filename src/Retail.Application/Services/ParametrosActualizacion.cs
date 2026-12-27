using Retail.Domain.Entities;

namespace Retail.Application.Services;

/// <summary>
/// Plazos de la actualización forzada (AU-20). Los comparten el agente (servidor y terminales), el servicio y la UI, para
/// que la cuenta regresiva que ve el cajero termine antes de que el servidor cierre las sesiones que queden.
/// </summary>
public static class ParametrosActualizacion
{
    /// <summary>Aviso que da el servidor si estuvo apagado a la hora programada y encuentra gente trabajando.</summary>
    public static readonly TimeSpan MargenConTerminales = TimeSpan.FromMinutes(5);

    /// <summary>Duración de la cuenta regresiva que muestra cada terminal antes de cerrarse sola.</summary>
    public static readonly TimeSpan CuentaRegresiva = TimeSpan.FromSeconds(60);

    /// <summary>Aviso mínimo si la terminal se enteró tarde (el latido corre cada minuto).</summary>
    public static readonly TimeSpan AvisoMinimo = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Lo que el servidor espera, después de la hora programada, a que las terminales se cierren solas. Vencido, borra las
    /// sesiones que queden (una PC colgada o con una versión que todavía no sabe cerrarse).
    /// </summary>
    public static readonly TimeSpan GraciaCierreForzado = TimeSpan.FromMinutes(2);

    /// <summary>Si falta menos que esto para la hora programada, la tarea del servidor se queda esperándola.</summary>
    public static readonly TimeSpan VentanaDeEspera = TimeSpan.FromMinutes(10);

    /// <summary>Cada cuánto vuelve a mirar el agente mientras espera.</summary>
    public static readonly TimeSpan IntervaloDeSondeo = TimeSpan.FromSeconds(5);

    /// <summary>Lo que el agente de una terminal espera a que Retail termine de cerrarse en esa PC.</summary>
    public static readonly TimeSpan EsperaCierreDeRetail = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Un aviso de actualización más viejo que esto se ignora: si la tarea del servidor murió a mitad de camino, las
    /// terminales no quedan bloqueadas ni se cierran para siempre.
    /// </summary>
    public static readonly TimeSpan VigenciaDelAviso = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Lo que se espera a que el servidor empiece tras "Actualizar ahora": un ciclo de su tarea (5 minutos) y un margen. Si no
    /// informó ningún avance, no está trabajando y las terminales vuelven a abrir.
    /// </summary>
    public static readonly TimeSpan EsperaDeInicio = TimeSpan.FromMinutes(6);

    /// <summary>Cuánto vale un aviso de actualización según si el servidor ya empezó a aplicarla.</summary>
    public static TimeSpan VigenciaPara(string? motivo) =>
        RegistroActualizacion.EsMotivoEnCurso(motivo) && RegistroActualizacion.ObtenerProgreso(motivo) is null
            ? EsperaDeInicio
            : VigenciaDelAviso;
}
