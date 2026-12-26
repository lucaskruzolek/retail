namespace Retail.Infrastructure.Nube;

/// <summary>
/// Acceso a la copia de la base en la nube (Supabase). La dirección y la clave pública identifican el proyecto y no son
/// secretas: por sí solas no dan acceso a ningún dato. El token sí lo es y va cifrado en <c>appsettings.local.json</c>.
/// </summary>
public sealed class NubeOptions
{
    public const string SectionName = "Nube";

    public string Url { get; set; } = string.Empty;

    public string ClavePublica { get; set; } = string.Empty;

    /// <summary>Token del rol <c>retail_sync</c>, cifrado con <c>Retail.Cli cifrar-token-nube</c>. Vacío = función apagada.</summary>
    public string TokenCifrado { get; set; } = string.Empty;

    public bool EstaConfigurada =>
        !string.IsNullOrWhiteSpace(Url) && !string.IsNullOrWhiteSpace(ClavePublica) && !string.IsNullOrWhiteSpace(TokenCifrado);
}
