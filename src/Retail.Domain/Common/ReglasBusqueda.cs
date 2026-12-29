using System.Globalization;

namespace Retail.Domain.Common;

/// <summary>
/// Reglas de las barras de búsqueda: cada palabra escrita tiene que aparecer, en cualquier orden, y primero van los
/// resultados que más se parecen a lo tipeado. Las consultas SQL aplican las mismas reglas sobre columnas.
/// </summary>
public static class ReglasBusqueda
{
    /// <summary>Tope de palabras consideradas, para acotar el tamaño de la consulta.</summary>
    public const int MaximoPalabras = 8;

    // Sin distinguir mayúsculas ni tildes, pero sí la ñ: igual que la collation Modern_Spanish_CI_AI.
    private const CompareOptions Opciones = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    private static readonly CompareInfo Comparacion = CultureInfo.GetCultureInfo("es-AR").CompareInfo;

    public static IReadOnlyList<string> Palabras(string? texto)
    {
        return (texto ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaximoPalabras)
            .ToList();
    }

    /// <summary>El texto contiene el fragmento tal como se escribió (códigos, documentos, correos).</summary>
    public static bool Contiene(string? texto, string fragmento)
    {
        ArgumentNullException.ThrowIfNull(fragmento);
        return texto is not null && Comparacion.IndexOf(texto, fragmento.Trim(), Opciones) >= 0;
    }

    /// <summary>Cada palabra del término aparece en alguno de los campos.</summary>
    public static bool Coincide(string? termino, params string?[] campos)
    {
        ArgumentNullException.ThrowIfNull(campos);
        return Palabras(termino).All(palabra => campos.Any(campo => Contiene(campo, palabra)));
    }

    /// <summary>
    /// Orden de cercanía (menor es mejor): 0 empieza con lo escrito, 1 lo contiene seguido, 2 empieza con la primera
    /// palabra, 3 el resto.
    /// </summary>
    public static int Relevancia(string? texto, string? termino)
    {
        var palabras = Palabras(termino);
        if (texto is null || palabras.Count == 0)
        {
            return 3;
        }

        var frase = string.Join(' ', palabras);
        if (Comparacion.IsPrefix(texto, frase, Opciones))
        {
            return 0;
        }

        if (Comparacion.IndexOf(texto, frase, Opciones) >= 0)
        {
            return 1;
        }

        return Comparacion.IsPrefix(texto, palabras[0], Opciones) ? 2 : 3;
    }
}
