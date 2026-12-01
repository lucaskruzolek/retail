using System.Text;
using System.Text.Json;
using FluentAssertions;
using Retail.Application.DTOs.Fiscal;
using Retail.Domain.Enums;
using Retail.Infrastructure.Hardware;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests;

/// <summary>
/// URL del QR de la factura electrónica (RG 4892, FE-22): se decodifica el Base64 y se compara el JSON con el esquema
/// de la especificación de AFIP.
/// </summary>
public class CodigoQrFiscalTests
{
    private static DatosFiscalesTicketDto CrearDatos(
        EstadoComprobanteFiscalEnum estado = EstadoComprobanteFiscalEnum.Autorizado,
        TipoComprobanteFiscalEnum tipo = TipoComprobanteFiscalEnum.FacturaB,
        TipoDocumentoEnum? tipoDocumento = null,
        string? numeroDocumento = null)
    {
        bool autorizado = estado == EstadoComprobanteFiscalEnum.Autorizado;
        return new DatosFiscalesTicketDto
        {
            Comprobante = new ComprobanteFiscalDto
            {
                IdComprobante = 1,
                IdVenta = 1,
                TipoComprobante = tipo,
                PuntoVenta = 3,
                NumeroComprobante = autorizado ? 1234 : null,
                Estado = estado,
                Cae = autorizado ? "74123456789012" : null,
                FechaVtoCae = autorizado ? new DateOnly(2026, 10, 25) : null,
                FechaComprobante = autorizado ? new DateOnly(2026, 10, 15) : null,
                ImporteTotal = 11178.50m,
                CantidadIntentos = 1
            },
            CuitEmisor = "30112233449",
            CondicionFiscalEmisor = CondicionFiscalEmisorEnum.ResponsableInscripto,
            ReceptorTipoDocumento = tipoDocumento,
            ReceptorNumeroDocumento = numeroDocumento,
            ReceptorCondicionIva = tipoDocumento is null ? CondicionIvaEnum.ConsumidorFinal : CondicionIvaEnum.ResponsableInscripto,
            IvaContenido = 0m
        };
    }

    private static string DecodificarJson(string url)
    {
        url.Should().StartWith("https://www.afip.gob.ar/fe/qr/?p=");
        string base64 = url["https://www.afip.gob.ar/fe/qr/?p=".Length..];
        return Encoding.UTF8.GetString(Convert.FromBase64String(base64));
    }

    [Fact]
    public void Generar_ConsumidorFinalAnonimo_OmiteLosDatosDelReceptor()
    {
        // Act
        string url = CodigoQrFiscal.Generar(CrearDatos());

        // Assert: el JSON exacto, en el orden de la especificación y con punto decimal.
        DecodificarJson(url).Should().Be(
            "{\"ver\":1,\"fecha\":\"2026-10-15\",\"cuit\":30112233449,\"ptoVta\":3,\"tipoCmp\":6,\"nroCmp\":1234," +
            "\"importe\":11178.50,\"moneda\":\"PES\",\"ctz\":1,\"tipoCodAut\":\"E\",\"codAut\":74123456789012}");
    }

    [Fact]
    public void Generar_ReceptorConCuit_IncluyeTipoYNumeroDeDocumento()
    {
        // Act
        string url = CodigoQrFiscal.Generar(CrearDatos(
            tipo: TipoComprobanteFiscalEnum.FacturaA,
            tipoDocumento: TipoDocumentoEnum.Cuit,
            numeroDocumento: "30712345678"));

        // Assert
        using var json = JsonDocument.Parse(DecodificarJson(url));
        var raiz = json.RootElement;
        raiz.GetProperty("tipoCmp").GetInt32().Should().Be(1);
        raiz.GetProperty("tipoDocRec").GetInt32().Should().Be(80);
        raiz.GetProperty("nroDocRec").GetInt64().Should().Be(30712345678);
        raiz.GetProperty("importe").GetDecimal().Should().Be(11178.50m);
    }

    [Theory]
    [InlineData(TipoDocumentoEnum.Dni, "30123456", 96)]
    [InlineData(TipoDocumentoEnum.Cuil, "20301234567", 86)]
    public void Generar_ReceptorConOtroDocumento_UsaElCodigoDeAfip(TipoDocumentoEnum tipo, string numero, int codigoEsperado)
    {
        // Act
        string url = CodigoQrFiscal.Generar(CrearDatos(tipoDocumento: tipo, numeroDocumento: numero));

        // Assert
        using var json = JsonDocument.Parse(DecodificarJson(url));
        json.RootElement.GetProperty("tipoDocRec").GetInt32().Should().Be(codigoEsperado);
        json.RootElement.GetProperty("nroDocRec").GetInt64().Should().Be(long.Parse(numero, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Generar_FacturaC_UsaElCodigoOnce()
    {
        // Act
        string url = CodigoQrFiscal.Generar(CrearDatos(tipo: TipoComprobanteFiscalEnum.FacturaC));

        // Assert
        using var json = JsonDocument.Parse(DecodificarJson(url));
        json.RootElement.GetProperty("tipoCmp").GetInt32().Should().Be(11);
    }

    [Fact]
    public void Generar_ComprobanteSinAutorizar_Lanza()
    {
        // Act
        Action act = () => CodigoQrFiscal.Generar(CrearDatos(EstadoComprobanteFiscalEnum.Incierto));

        // Assert
        act.Should().Throw<ArgumentException>().WithMessage("*autorizado*");
    }
}
