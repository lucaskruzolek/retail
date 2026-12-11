using System.Security.Cryptography;
using Retail.Application.Interfaces.Infrastructure;

namespace Retail.Infrastructure.Actualizaciones;

/// <summary>
/// Verifica la firma ECDSA P-256 / SHA-256 del manifiesto con la clave pública compilada en el producto (AU-4, RNF-13).
/// </summary>
/// <remarks>
/// La firma tiene el formato IEEE P1363 (<c>r || s</c>, 64 bytes), el que produce el workflow de publicación. Quien
/// consiga escribir en el bucket no puede fabricar una firma válida sin la clave privada, que vive solo en GitHub
/// Secrets. Cualquier firma mal formada es simplemente "inválida": este puerto nunca lanza por datos hostiles.
/// </remarks>
public sealed class VerificadorFirmaEcdsa : IVerificadorFirma
{
    private const string NombreRecurso = "Retail.Infrastructure.Actualizaciones.clave-publica-actualizaciones.pem";

    /// <summary>
    /// Largo de una firma P-256 en formato P1363: dos enteros de 32 bytes.
    /// </summary>
    private const int LongitudFirma = 64;

    private readonly string _clavePublicaPem;

    /// <summary>
    /// Constructor para pruebas, que firman con un par generado en el momento.
    /// </summary>
    public VerificadorFirmaEcdsa(string clavePublicaPem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clavePublicaPem);

        // Se importa una vez para fallar al arrancar, y no en la primera actualización, si la clave es ilegible.
        using var prueba = ECDsa.Create();
        prueba.ImportFromPem(clavePublicaPem);
        _clavePublicaPem = clavePublicaPem;
    }

    /// <summary>
    /// Crea el verificador con la clave pública incrustada en este ensamblado.
    /// </summary>
    public static VerificadorFirmaEcdsa CrearConClaveEmbebida()
    {
        using var flujo = typeof(VerificadorFirmaEcdsa).Assembly.GetManifestResourceStream(NombreRecurso)
            ?? throw new InvalidOperationException($"Falta el recurso embebido '{NombreRecurso}'.");
        using var lector = new StreamReader(flujo);
        return new VerificadorFirmaEcdsa(lector.ReadToEnd());
    }

    public bool EsValida(byte[] contenido, byte[] firma)
    {
        if (contenido is null || firma is null || firma.Length != LongitudFirma)
        {
            return false;
        }

        try
        {
            // Una instancia por llamada: ECDsa no garantiza seguridad entre hilos y la verificación ocurre unas pocas
            // veces por día, así que importar el PEM cada vez no tiene costo apreciable.
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportFromPem(_clavePublicaPem);
            return ecdsa.VerifyData(contenido, firma, HashAlgorithmName.SHA256);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}
