using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Retail.Application.DTOs.Fiscal;
using Retail.Domain.Enums;
using Retail.Infrastructure.ExternalServices.ArcaSdk;

namespace Retail.Infrastructure.Hardware;

/// <summary>
/// Arma la URL del código QR que debe llevar toda factura electrónica (RG 4892 de AFIP): la dirección
/// <c>https://www.afip.gob.ar/fe/qr/?p=</c> seguida del Base64 de un JSON con los datos del comprobante. Quien lo
/// escanea llega a la página de AFIP que verifica la factura. La impresora de desarrollo imprime la URL como texto
/// (Ley 6) y una impresora real la convertiría en el dibujo del QR. Los códigos (tipo de comprobante, tipo de
/// documento) salen de <see cref="CodigosArca"/>, la misma tabla que usa el voucher enviado a ARCA.
/// </summary>
internal static class CodigoQrFiscal
{
    internal const string UrlBase = "https://www.afip.gob.ar/fe/qr/?p=";

    private const int VersionDelFormato = 1;
    private const string MonedaPesos = "PES";
    private const string TipoCodigoAutorizacionCae = "E";

    private static readonly JsonSerializerOptions Opciones = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    /// Genera la URL del QR de un comprobante autorizado. Para un consumidor final anónimo se omiten los datos del
    /// receptor, como indica la especificación.
    /// </summary>
    /// <exception cref="ArgumentException">El comprobante no está autorizado: sin CAE no hay QR que imprimir.</exception>
    public static string Generar(DatosFiscalesTicketDto datos)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var comprobante = datos.Comprobante;
        if (comprobante.Estado != EstadoComprobanteFiscalEnum.Autorizado
            || comprobante.Cae is null
            || comprobante.NumeroComprobante is not int numero
            || comprobante.FechaComprobante is not DateOnly fecha)
        {
            throw new ArgumentException("Solo un comprobante autorizado tiene código QR.", nameof(datos));
        }

        int? tipoDocumento = null;
        long? numeroDocumento = null;
        if (datos.ReceptorTipoDocumento is not null
            && CodigosArca.TryDocumento(
                datos.ReceptorTipoDocumento,
                datos.ReceptorNumeroDocumento,
                out int docTipo,
                out long docNro))
        {
            tipoDocumento = docTipo;
            numeroDocumento = docNro;
        }

        var cuerpo = new CuerpoQr
        {
            Version = VersionDelFormato,
            Fecha = fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Cuit = long.Parse(datos.CuitEmisor, CultureInfo.InvariantCulture),
            PuntoVenta = comprobante.PuntoVenta,
            TipoComprobante = CodigosArca.TipoComprobante(comprobante.TipoComprobante),
            NumeroComprobante = numero,
            Importe = comprobante.ImporteTotal,
            Moneda = MonedaPesos,
            Cotizacion = 1,
            TipoDocumentoReceptor = tipoDocumento,
            NumeroDocumentoReceptor = numeroDocumento,
            TipoCodigoAutorizacion = TipoCodigoAutorizacionCae,
            CodigoAutorizacion = long.Parse(comprobante.Cae, CultureInfo.InvariantCulture)
        };

        string json = JsonSerializer.Serialize(cuerpo, Opciones);
        return UrlBase + Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
    }

    // El orden de las propiedades es el orden del JSON, igual que en los ejemplos de la especificación de AFIP.
    private sealed class CuerpoQr
    {
        [JsonPropertyName("ver")]
        public required int Version { get; init; }

        [JsonPropertyName("fecha")]
        public required string Fecha { get; init; }

        [JsonPropertyName("cuit")]
        public required long Cuit { get; init; }

        [JsonPropertyName("ptoVta")]
        public required int PuntoVenta { get; init; }

        [JsonPropertyName("tipoCmp")]
        public required int TipoComprobante { get; init; }

        [JsonPropertyName("nroCmp")]
        public required int NumeroComprobante { get; init; }

        [JsonPropertyName("importe")]
        public required decimal Importe { get; init; }

        [JsonPropertyName("moneda")]
        public required string Moneda { get; init; }

        [JsonPropertyName("ctz")]
        public required int Cotizacion { get; init; }

        [JsonPropertyName("tipoDocRec")]
        public int? TipoDocumentoReceptor { get; init; }

        [JsonPropertyName("nroDocRec")]
        public long? NumeroDocumentoReceptor { get; init; }

        [JsonPropertyName("tipoCodAut")]
        public required string TipoCodigoAutorizacion { get; init; }

        [JsonPropertyName("codAut")]
        public required long CodigoAutorizacion { get; init; }
    }
}
