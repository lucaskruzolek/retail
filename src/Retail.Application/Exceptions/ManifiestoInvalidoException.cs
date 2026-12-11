namespace Retail.Application.Exceptions;

/// <summary>
/// El manifiesto de actualizaciones no es confiable: la firma no coincide, el JSON está mal formado o sus datos no
/// pasan la validación. Nunca se instala nada a partir de un manifiesto así.
/// </summary>
public class ManifiestoInvalidoException : Exception
{
    public ManifiestoInvalidoException(string message)
        : base(message)
    {
    }

    public ManifiestoInvalidoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
