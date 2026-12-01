namespace Retail.Infrastructure.ExternalServices.ArcaSdk;

/// <summary>Qué debe hacer la aplicación tras un chequeo periódico del sidecar fiscal (FE-38).</summary>
internal enum AccionSupervisionSidecar
{
    /// <summary>El sidecar responde o todavía no hay evidencia suficiente de que cayó.</summary>
    Seguir,

    /// <summary>Cayó y hay con qué lanzarlo: se descarta el proceso propio, si existía, y se lanza otro.</summary>
    Relanzar,

    /// <summary>Cayó pero faltan Node.js o el sidecar compilado: se sigue en contingencia (RF-17).</summary>
    NoSePuedeRelanzar
}

/// <summary>
/// Regla pura de la supervisión del sidecar (FE-39), con el mismo patrón que <see cref="DecisionArranqueSidecar"/>:
/// no toca disco, red ni procesos, así que se prueba con una tabla de verdad.
/// </summary>
internal readonly record struct DecisionSupervisionSidecar(AccionSupervisionSidecar Accion, string? Motivo = null)
{
    /// <summary>Fallos consecutivos de <c>/health</c> que se toleran antes de actuar (evita relanzar por un pico de carga).</summary>
    internal const int UmbralDeFallos = 2;

    /// <summary>Tope de la espera creciente entre relanzamientos fallidos (FE-40).</summary>
    internal static readonly TimeSpan EsperaMaxima = TimeSpan.FromMinutes(5);

    /// <param name="respondioUltimoChequeo">Si <c>/health</c> respondió en el chequeo que se evalúa.</param>
    /// <param name="fallosConsecutivos">Chequeos seguidos sin respuesta, incluido el actual.</param>
    /// <param name="procesoPropioTerminado">El proceso que lanzó la aplicación existía y ya terminó.</param>
    /// <param name="existeNode">Existe el ejecutable de Node.js configurado.</param>
    /// <param name="existeSidecar">Existe el sidecar compilado configurado.</param>
    public static DecisionSupervisionSidecar Evaluar(
        bool respondioUltimoChequeo,
        int fallosConsecutivos,
        bool procesoPropioTerminado,
        bool existeNode,
        bool existeSidecar)
    {
        if (respondioUltimoChequeo)
        {
            return new DecisionSupervisionSidecar(AccionSupervisionSidecar.Seguir);
        }

        var caido = procesoPropioTerminado || fallosConsecutivos >= UmbralDeFallos;
        if (!caido)
        {
            return new DecisionSupervisionSidecar(AccionSupervisionSidecar.Seguir);
        }

        if (!existeNode)
        {
            return new DecisionSupervisionSidecar(
                AccionSupervisionSidecar.NoSePuedeRelanzar,
                "no se encontró el ejecutable de Node.js (ArcaSettings:RutaNode)");
        }

        if (!existeSidecar)
        {
            return new DecisionSupervisionSidecar(
                AccionSupervisionSidecar.NoSePuedeRelanzar,
                "no se encontró el sidecar compilado (ArcaSettings:RutaSidecar)");
        }

        return new DecisionSupervisionSidecar(AccionSupervisionSidecar.Relanzar);
    }

    /// <summary>
    /// Espera antes del próximo relanzamiento tras <paramref name="intentos"/> relanzamientos fallidos seguidos (FE-40):
    /// <c>básica × 2^(intentos-1)</c> con tope de 5 minutos. Con 0 intentos es la espera básica.
    /// </summary>
    public static TimeSpan EsperaTrasRelanzamientosFallidos(int intentos, TimeSpan basica)
    {
        if (intentos <= 1)
        {
            return basica;
        }

        // Más de 30 duplicaciones desbordarían el cálculo y de todos modos superan el tope.
        var factor = 1L << Math.Min(intentos - 1, 30);
        var ticks = basica.Ticks > EsperaMaxima.Ticks / factor ? EsperaMaxima.Ticks : basica.Ticks * factor;
        return TimeSpan.FromTicks(Math.Min(ticks, EsperaMaxima.Ticks));
    }
}
