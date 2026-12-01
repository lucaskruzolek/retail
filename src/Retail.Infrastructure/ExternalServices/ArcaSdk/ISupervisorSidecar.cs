namespace Retail.Infrastructure.ExternalServices.ArcaSdk;

/// <summary>
/// Señal de aviso al supervisor del sidecar (FE-42). La emite <see cref="ArcaClient"/> ante una falla de transporte
/// para que el supervisor verifique <c>/health</c> ya, sin esperar el ciclo. Es pública porque <see cref="ArcaClient"/>
/// la recibe en su constructor público; es una dependencia opcional (<c>Retail.Cli</c> y las pruebas no la tienen).
/// </summary>
public interface ISupervisorSidecar
{
    /// <summary>Pide una verificación inmediata. No espera nada; varias solicitudes seguidas valen por una.</summary>
    void SolicitarVerificacion();
}
