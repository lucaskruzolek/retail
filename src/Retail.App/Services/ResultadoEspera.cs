namespace Retail.App.Services;

/// <summary>Cómo terminó la espera de una actualización.</summary>
/// <param name="Actualizada">En esta PC quedó activa una versión distinta de la que está corriendo.</param>
/// <param name="Motivo">Por qué no se actualizó, para mostrárselo al usuario.</param>
public sealed record ResultadoEspera(bool Actualizada, string? Motivo = null);
