using System.Text.RegularExpressions;
using Retail.Domain.Exceptions;

namespace Retail.Domain.ValueObjects;

/// <summary>
/// Versión del producto con el orden de SemVer 2.0 (<c>1.3.0</c>, <c>1.3.0-rc.1</c>). Compara versiones de verdad:
/// como texto, <c>1.10.0</c> sería menor que <c>1.9.0</c>, y el actualizador decidiría mal qué instalar (AU-5).
/// </summary>
/// <remarks>
/// Acepta una <c>v</c> inicial (la etiqueta de Git) y descarta el sufijo <c>+compilación</c>, que SemVer manda ignorar al
/// comparar. Los identificadores numéricos no admiten ceros a la izquierda: así dos textos distintos nunca son iguales.
/// </remarks>
public sealed partial class VersionProducto : IComparable<VersionProducto>, IEquatable<VersionProducto>
{
    private VersionProducto(int mayor, int menor, int parche, string? preliminar)
    {
        Mayor = mayor;
        Menor = menor;
        Parche = parche;
        Preliminar = preliminar;
    }

    public int Mayor { get; }

    public int Menor { get; }

    public int Parche { get; }

    /// <summary>
    /// Sufijo preliminar (<c>rc.1</c>), o <c>null</c> si es una versión final.
    /// </summary>
    public string? Preliminar { get; }

    public static VersionProducto Parse(string texto)
    {
        if (!TryParse(texto, out var version))
        {
            throw new DomainException($"'{texto}' no es una versión válida (se espera por ejemplo 1.3.0 o 1.3.0-rc.1).");
        }

        return version!;
    }

    public static bool TryParse(string? texto, out VersionProducto? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return false;
        }

        var limpio = texto.Trim();
        if (limpio[0] is 'v' or 'V')
        {
            limpio = limpio[1..];
        }

        var posicionCompilacion = limpio.IndexOf('+');
        if (posicionCompilacion >= 0)
        {
            limpio = limpio[..posicionCompilacion];
        }

        var coincidencia = FormatoVersion().Match(limpio);
        if (!coincidencia.Success
            || !int.TryParse(coincidencia.Groups["mayor"].Value, out var mayor)
            || !int.TryParse(coincidencia.Groups["menor"].Value, out var menor)
            || !int.TryParse(coincidencia.Groups["parche"].Value, out var parche))
        {
            return false;
        }

        var preliminar = coincidencia.Groups["pre"].Success ? coincidencia.Groups["pre"].Value : null;
        version = new VersionProducto(mayor, menor, parche, preliminar);
        return true;
    }

    public int CompareTo(VersionProducto? other)
    {
        if (other is null)
        {
            return 1;
        }

        var porNumeros = Mayor.CompareTo(other.Mayor);
        if (porNumeros != 0)
        {
            return porNumeros;
        }

        porNumeros = Menor.CompareTo(other.Menor);
        if (porNumeros != 0)
        {
            return porNumeros;
        }

        porNumeros = Parche.CompareTo(other.Parche);
        if (porNumeros != 0)
        {
            return porNumeros;
        }

        // Una versión final es mayor que la misma con sufijo preliminar.
        if (Preliminar is null || other.Preliminar is null)
        {
            return (Preliminar is null ? 1 : 0) - (other.Preliminar is null ? 1 : 0);
        }

        return CompararPreliminares(Preliminar, other.Preliminar);
    }

    public bool Equals(VersionProducto? other) => other is not null && CompareTo(other) == 0;

    public override bool Equals(object? obj) => Equals(obj as VersionProducto);

    public override int GetHashCode() => HashCode.Combine(Mayor, Menor, Parche, Preliminar);

    /// <summary>
    /// Forma canónica: <c>1.3.0</c> o <c>1.3.0-rc.1</c> (sin <c>v</c> ni compilación).
    /// </summary>
    public override string ToString()
    {
        var basico = $"{Mayor}.{Menor}.{Parche}";
        return Preliminar is null ? basico : $"{basico}-{Preliminar}";
    }

    public static bool operator ==(VersionProducto? izquierda, VersionProducto? derecha) =>
        izquierda is null ? derecha is null : izquierda.Equals(derecha);

    public static bool operator !=(VersionProducto? izquierda, VersionProducto? derecha) => !(izquierda == derecha);

    public static bool operator <(VersionProducto? izquierda, VersionProducto? derecha) =>
        izquierda is null ? derecha is not null : izquierda.CompareTo(derecha) < 0;

    public static bool operator >(VersionProducto? izquierda, VersionProducto? derecha) =>
        izquierda is not null && izquierda.CompareTo(derecha) > 0;

    public static bool operator <=(VersionProducto? izquierda, VersionProducto? derecha) => !(izquierda > derecha);

    public static bool operator >=(VersionProducto? izquierda, VersionProducto? derecha) => !(izquierda < derecha);

    private static int CompararPreliminares(string izquierda, string derecha)
    {
        var identificadoresIzquierda = izquierda.Split('.');
        var identificadoresDerecha = derecha.Split('.');
        var comunes = Math.Min(identificadoresIzquierda.Length, identificadoresDerecha.Length);

        for (var i = 0; i < comunes; i++)
        {
            var resultado = CompararIdentificadores(identificadoresIzquierda[i], identificadoresDerecha[i]);
            if (resultado != 0)
            {
                return resultado;
            }
        }

        // Con todos los identificadores comunes iguales, gana el que tiene más.
        return identificadoresIzquierda.Length.CompareTo(identificadoresDerecha.Length);
    }

    private static int CompararIdentificadores(string izquierda, string derecha)
    {
        var izquierdaNumerico = izquierda.All(char.IsAsciiDigit);
        var derechaNumerico = derecha.All(char.IsAsciiDigit);

        if (izquierdaNumerico && derechaNumerico)
        {
            // Sin ceros a la izquierda, el más largo es el mayor; a igual largo, el orden ordinal es el numérico.
            var porLargo = izquierda.Length.CompareTo(derecha.Length);
            return porLargo != 0 ? porLargo : Math.Sign(string.CompareOrdinal(izquierda, derecha));
        }

        if (izquierdaNumerico != derechaNumerico)
        {
            // Los numéricos van antes que los alfanuméricos.
            return izquierdaNumerico ? -1 : 1;
        }

        return Math.Sign(string.CompareOrdinal(izquierda, derecha));
    }

    [GeneratedRegex(@"^(?<mayor>\d+)\.(?<menor>\d+)\.(?<parche>\d+)(?:-(?<pre>(?:0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*)(?:\.(?:0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*))*))?$")]
    private static partial Regex FormatoVersion();
}
