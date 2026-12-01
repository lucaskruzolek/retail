namespace Retail.App.Services;

/// <summary>
/// Un aviso visible en pantalla. Es una clase y no un <c>record</c> a propósito: dos avisos con el mismo texto son avisos
/// distintos (cada uno con su temporizador), así que se distinguen por identidad y no por valor.
/// </summary>
public sealed class AvisoFlotante
{
    public AvisoFlotante(string texto, TipoAvisoFlotanteEnum tipo)
    {
        Texto = texto;
        Tipo = tipo;
    }

    public string Texto { get; }

    public TipoAvisoFlotanteEnum Tipo { get; }
}
