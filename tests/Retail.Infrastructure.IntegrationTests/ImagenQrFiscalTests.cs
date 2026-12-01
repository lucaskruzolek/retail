using FluentAssertions;
using Retail.Application.DTOs.Fiscal;
using Retail.Domain.Enums;
using Retail.Infrastructure.Hardware;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests;

/// <summary>Imagen PNG del QR de la factura (RG 4892): se verifica que sea un PNG válido y que solo exista si hay CAE.</summary>
public class ImagenQrFiscalTests
{
    private static readonly byte[] FirmaPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    [Fact]
    public void GenerarPng_ConUnaUrl_DevuelvePngValido()
    {
        // Act
        var png = ImagenQrFiscal.GenerarPng("https://www.afip.gob.ar/fe/qr/?p=eyJ2ZXIiOjF9");

        // Assert
        png.Take(FirmaPng.Length).Should().Equal(FirmaPng);
        png.Length.Should().BeGreaterThan(200);
    }

    [Fact]
    public void Generar_ComprobanteAutorizado_DevuelvePngDeAlMenos21ModulosDeDiezPixeles()
    {
        // Act
        var png = ImagenQrFiscal.Generar(CrearDatos(EstadoComprobanteFiscalEnum.Autorizado));

        // Assert: el ancho está en el chunk IHDR (bytes 16 a 19, big endian); una versión 1 del QR tiene 21 módulos.
        png.Take(FirmaPng.Length).Should().Equal(FirmaPng);
        var ancho = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
        ancho.Should().BeGreaterThanOrEqualTo(21 * ImagenQrFiscal.PixelesPorModulo);
    }

    [Fact]
    public void Generar_ComprobanteNoAutorizado_LanzaArgumentException()
    {
        // Act
        var act = () => ImagenQrFiscal.Generar(CrearDatos(EstadoComprobanteFiscalEnum.Incierto));

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    private static DatosFiscalesTicketDto CrearDatos(EstadoComprobanteFiscalEnum estado)
    {
        var autorizado = estado == EstadoComprobanteFiscalEnum.Autorizado;
        return new DatosFiscalesTicketDto
        {
            Comprobante = new ComprobanteFiscalDto
            {
                IdComprobante = 1,
                IdVenta = 1,
                TipoComprobante = TipoComprobanteFiscalEnum.FacturaB,
                PuntoVenta = 3,
                NumeroComprobante = 127,
                Estado = estado,
                Cae = autorizado ? "74123456789012" : null,
                FechaVtoCae = autorizado ? new DateOnly(2026, 12, 8) : null,
                FechaComprobante = autorizado ? new DateOnly(2026, 11, 28) : null,
                ImporteTotal = 1210m,
                CantidadIntentos = 1
            },
            CuitEmisor = "30112233449",
            CondicionFiscalEmisor = CondicionFiscalEmisorEnum.ResponsableInscripto,
            ReceptorCondicionIva = CondicionIvaEnum.ConsumidorFinal,
            IvaContenido = 210m
        };
    }
}
