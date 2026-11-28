namespace Retail.Infrastructure.ExternalServices.ArcaSdk;

/// <summary>Qué debe hacer la aplicación con el sidecar fiscal al iniciar (FE-24).</summary>
internal enum AccionArranqueSidecar
{
    /// <summary>Usa el emulador, o el sidecar ya responde: no hay nada que lanzar.</summary>
    NoHacerNada,

    /// <summary>El sidecar no responde y hay con qué lanzarlo.</summary>
    Lanzar,

    /// <summary>El sidecar no responde y faltan Node.js o el sidecar compilado: se sigue en contingencia (RF-17).</summary>
    NoSePuedeLanzar
}

/// <summary>
/// Regla pura del arranque del sidecar (FE-24): no toca disco, red ni procesos, así que se prueba con una tabla de
/// verdad. El servicio que la aplica reúne los cuatro datos y ejecuta lo que ella decide.
/// </summary>
internal readonly record struct DecisionArranqueSidecar(AccionArranqueSidecar Accion, string? Motivo = null)
{
    public static DecisionArranqueSidecar Evaluar(bool usaEmulador, bool sidecarResponde, bool existeNode, bool existeSidecar)
    {
        if (usaEmulador || sidecarResponde)
        {
            return new DecisionArranqueSidecar(AccionArranqueSidecar.NoHacerNada);
        }

        if (!existeNode)
        {
            return new DecisionArranqueSidecar(
                AccionArranqueSidecar.NoSePuedeLanzar,
                "no se encontró el ejecutable de Node.js (ArcaSettings:RutaNode)");
        }

        if (!existeSidecar)
        {
            return new DecisionArranqueSidecar(
                AccionArranqueSidecar.NoSePuedeLanzar,
                "no se encontró el sidecar compilado (ArcaSettings:RutaSidecar)");
        }

        return new DecisionArranqueSidecar(AccionArranqueSidecar.Lanzar);
    }
}
