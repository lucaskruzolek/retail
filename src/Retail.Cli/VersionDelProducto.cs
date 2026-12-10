using System.Reflection;

namespace Retail.Cli;

/// <summary>
/// Versión del producto que lleva el ejecutable (la que compila <c>-p:Version</c> desde la etiqueta de Git, AU-14).
/// </summary>
internal static class VersionDelProducto
{
    /// <summary>
    /// <c>AssemblyInformationalVersion</c> sin el sufijo <c>+compilación</c> que agrega el SDK.
    /// </summary>
    public static string Obtener()
    {
        var ensamblado = typeof(VersionDelProducto).Assembly;
        var version = ensamblado.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? ensamblado.GetName().Version?.ToString()
            ?? "desconocida";

        var corte = version.IndexOf('+', StringComparison.Ordinal);
        return corte > 0 ? version[..corte] : version;
    }
}
