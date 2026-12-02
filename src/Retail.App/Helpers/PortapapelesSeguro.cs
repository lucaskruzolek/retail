using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Retail.App.Helpers;

/// <summary>
/// Copia texto o imágenes al portapapeles sin lanzar excepciones: otra aplicación puede tenerlo bloqueado un instante
/// (<c>COMException</c> con <c>CLIPBRD_E_CANT_OPEN</c>), por eso se reintenta unas pocas veces antes de rendirse.
/// </summary>
public static class PortapapelesSeguro
{
    private const int Intentos = 3;
    private const int EsperaEntreIntentosMs = 50;

    /// <returns><c>true</c> si el texto quedó copiado; <c>false</c> si el portapapeles seguía bloqueado.</returns>
    public static bool TryCopiar(string texto)
    {
        return ConReintentos(() => Clipboard.SetText(texto));
    }

    /// <summary>
    /// Copia una imagen PNG. Se publica en dos formatos: el mapa de bits estándar de Windows y el formato "PNG"
    /// (con transparencia y sin recompresión), que es el que aceptan aplicaciones como WhatsApp Desktop y Web.
    /// </summary>
    /// <param name="png">Bytes de un archivo PNG.</param>
    /// <returns><c>true</c> si la imagen quedó copiada; <c>false</c> si el portapapeles seguía bloqueado.</returns>
    public static bool TryCopiarImagen(byte[] png)
    {
        ArgumentNullException.ThrowIfNull(png);

        var imagen = Decodificar(png);

        // copy: true materializa los datos en el portapapeles: siguen disponibles aunque la aplicación se cierre
        var datos = new DataObject();
        datos.SetImage(imagen);
        datos.SetData("PNG", new MemoryStream(png));

        return ConReintentos(() => Clipboard.SetDataObject(datos, copy: true));
    }

    private static BitmapImage Decodificar(byte[] png)
    {
        using var flujo = new MemoryStream(png);
        var imagen = new BitmapImage();
        imagen.BeginInit();
        imagen.StreamSource = flujo;
        imagen.CacheOption = BitmapCacheOption.OnLoad;
        imagen.EndInit();
        imagen.Freeze();
        return imagen;
    }

    private static bool ConReintentos(Action copiar)
    {
        for (var intento = 1; intento <= Intentos; intento++)
        {
            try
            {
                copiar();
                return true;
            }
            catch (ExternalException)
            {
                if (intento < Intentos)
                {
                    Thread.Sleep(EsperaEntreIntentosMs);
                }
            }
        }

        return false;
    }
}
