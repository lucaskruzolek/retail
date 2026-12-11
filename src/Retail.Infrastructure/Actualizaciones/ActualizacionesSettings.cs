namespace Retail.Infrastructure.Actualizaciones;

/// <summary>
/// Sección <c>Actualizaciones</c> de <c>appsettings.json</c> (Track 6.8, AU-12). Es configuración de cada PC: la
/// <see cref="UrlBase"/> vacía deshabilita la función y cada equipo puede cambiar el <see cref="Canal"/> en
/// <c>appsettings.local.json</c>.
/// </summary>
public class ActualizacionesSettings
{
    public const string SectionName = "Actualizaciones";

    /// <summary>
    /// Dirección pública (dominio propio de Cloudflare) del bucket de actualizaciones. Vacía: función deshabilitada.
    /// </summary>
    public string UrlBase { get; set; } = string.Empty;

    /// <summary>
    /// Canal que sigue esta PC: <c>piloto</c> (PC de desarrollo) o <c>estable</c> (comercio).
    /// </summary>
    public string Canal { get; set; } = "estable";

    /// <summary>
    /// Raíz de la instalación (la carpeta que contiene <c>versiones\</c> y <c>actual</c>). Vacía: se deduce de la carpeta
    /// desde la que corre el ejecutable.
    /// </summary>
    public string RutaInstalacion { get; set; } = string.Empty;
}
