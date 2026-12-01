using QRCoder;
using Retail.Application.DTOs.Fiscal;

namespace Retail.Infrastructure.Hardware;

/// <summary>
/// Dibuja el código QR de la RG 4892 como imagen PNG para la factura en PDF. La URL la arma <see cref="CodigoQrFiscal"/>
/// (la misma que imprime el ticket); acá solo se convierte en píxeles. Usa <see cref="PngByteQRCode"/>, que genera el PNG
/// sin <c>System.Drawing</c>.
/// </summary>
internal static class ImagenQrFiscal
{
    /// <summary>Píxeles por módulo: suficiente para que el QR se imprima nítido en A4 y lo lea un teléfono.</summary>
    internal const int PixelesPorModulo = 10;

    /// <summary>PNG del QR de un comprobante autorizado.</summary>
    /// <exception cref="ArgumentException">El comprobante no está autorizado (lo valida <see cref="CodigoQrFiscal"/>).</exception>
    public static byte[] Generar(DatosFiscalesTicketDto datos)
    {
        return GenerarPng(CodigoQrFiscal.Generar(datos));
    }

    /// <summary>PNG de un QR con el contenido indicado, con corrección de errores de nivel M.</summary>
    public static byte[] GenerarPng(string contenido)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contenido);

        using var generador = new QRCodeGenerator();
        using var datos = generador.CreateQrCode(contenido, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(datos);

        return png.GetGraphic(PixelesPorModulo);
    }
}
