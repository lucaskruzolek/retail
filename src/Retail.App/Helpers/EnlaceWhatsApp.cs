namespace Retail.App.Helpers;

/// <summary>
/// Arma el enlace de <em>click-to-chat</em> de WhatsApp (<c>https://wa.me/&lt;teléfono&gt;?text=&lt;texto&gt;</c>), que abre
/// WhatsApp Web o Desktop sin credenciales ni API (EP-01).
/// </summary>
public static class EnlaceWhatsApp
{
    /// <summary>
    /// Largo máximo de la URL (EP-08): más allá, la línea de comandos del navegador o el propio enlace pueden fallar.
    /// </summary>
    public const int LongitudMaximaUrl = 8000;

    private const string Base = "https://wa.me/";

    /// <param name="digitosTelefono">Teléfono internacional solo con dígitos, sin "+". Sin teléfono, WhatsApp muestra su selector de contactos (EP-03).</param>
    /// <param name="texto">Mensaje a precargar; vacío o nulo, no se agrega.</param>
    /// <returns>El enlace, o <c>null</c> si superaría <see cref="LongitudMaximaUrl"/> y hay que usar el portapapeles.</returns>
    public static Uri? Crear(string? digitosTelefono, string? texto)
    {
        var url = Base + digitosTelefono;

        if (!string.IsNullOrEmpty(texto))
        {
            url += "?text=" + Uri.EscapeDataString(texto);
        }

        return url.Length > LongitudMaximaUrl ? null : new Uri(url);
    }
}
