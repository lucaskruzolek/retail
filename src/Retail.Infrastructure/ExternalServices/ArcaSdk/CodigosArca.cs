using System.Globalization;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;

namespace Retail.Infrastructure.ExternalServices.ArcaSdk;

/// <summary>
/// Traducción de los enums del dominio a los códigos del vocabulario de ARCA (FE-27): <c>CbteTipo</c>, <c>DocTipo</c>,
/// <c>CondicionIVAReceptorId</c> y <c>AlicIva</c>. Es la única tabla de códigos del sistema: la comparten
/// <see cref="ArcaClient"/> (el voucher que viaja al sidecar) y <c>CodigoQrFiscal</c> (el QR de la RG 4892), para que
/// lo que se envía y lo que se imprime nunca puedan divergir. Si ARCA cambia un código, solo cambia este archivo.
/// </summary>
internal static class CodigosArca
{
    private const int DocTipoCuit = 80;
    private const int DocTipoCuil = 86;
    private const int DocTipoDni = 96;
    private const int DocTipoPasaporte = 94;
    private const int DocTipoSinIdentificar = 99;

    /// <summary><c>CbteTipo</c>: 1 = Factura A, 6 = Factura B, 11 = Factura C.</summary>
    public static int TipoComprobante(TipoComprobanteFiscalEnum tipo)
    {
        return tipo switch
        {
            TipoComprobanteFiscalEnum.FacturaA => 1,
            TipoComprobanteFiscalEnum.FacturaB => 6,
            TipoComprobanteFiscalEnum.FacturaC => 11,
            _ => throw new ArgumentOutOfRangeException(nameof(tipo), tipo, "Tipo de comprobante fiscal desconocido.")
        };
    }

    // La condición del receptor se informa siempre y de forma explícita (RG 5616): el sidecar solo la deduce si falta.
    public static int CondicionIvaReceptor(CondicionIvaEnum condicion)
    {
        return condicion switch
        {
            CondicionIvaEnum.ResponsableInscripto => 1,
            CondicionIvaEnum.Exento => 4,
            CondicionIvaEnum.ConsumidorFinal => 5,
            CondicionIvaEnum.Monotributo => 6,
            _ => throw new ArgumentOutOfRangeException(nameof(condicion), condicion, "Condición de IVA desconocida.")
        };
    }

    /// <summary><c>AlicIva.Id</c>: solo los tratamientos gravados tienen alícuota.</summary>
    public static int Alicuota(TratamientoIvaEnum tratamiento)
    {
        return tratamiento switch
        {
            TratamientoIvaEnum.Gravado21 => 5,
            TratamientoIvaEnum.Gravado10_5 => 4,
            _ => throw new ArgumentOutOfRangeException(nameof(tratamiento), tratamiento, "Solo los tratamientos gravados tienen alícuota.")
        };
    }

    /// <summary>
    /// Traduce el documento del receptor. El anónimo es <c>DocTipo</c> 99 con <c>DocNro</c> 0. Devuelve falso si el
    /// número no es puramente numérico, porque el voucher de ARCA solo admite un <c>DocNro</c> numérico.
    /// </summary>
    public static bool TryDocumento(ReceptorFiscal receptor, out int docTipo, out long docNro)
    {
        ArgumentNullException.ThrowIfNull(receptor);

        return TryDocumento(receptor.TipoDocumento, receptor.NumeroDocumento, out docTipo, out docNro);
    }

    /// <summary>Igual que la sobrecarga del receptor, a partir del tipo y el número de documento sueltos.</summary>
    public static bool TryDocumento(TipoDocumentoEnum? tipo, string? numero, out int docTipo, out long docNro)
    {
        if (tipo is not TipoDocumentoEnum tipoDocumento)
        {
            docTipo = DocTipoSinIdentificar;
            docNro = 0;
            return true;
        }

        docTipo = tipoDocumento switch
        {
            TipoDocumentoEnum.Cuit => DocTipoCuit,
            TipoDocumentoEnum.Cuil => DocTipoCuil,
            TipoDocumentoEnum.Dni => DocTipoDni,
            TipoDocumentoEnum.Pasaporte => DocTipoPasaporte,
            _ => throw new ArgumentOutOfRangeException(nameof(tipo), tipoDocumento, "Tipo de documento desconocido.")
        };

        docNro = 0;
        return numero is not null
            && numero.All(char.IsAsciiDigit)
            && long.TryParse(numero, NumberStyles.None, CultureInfo.InvariantCulture, out docNro);
    }

    /// <summary>Traducción inversa de <c>DocTipo</c>; <c>null</c> si no es un documento que el dominio conozca.</summary>
    public static TipoDocumentoEnum? TipoDocumentoDeVuelta(int? docTipo)
    {
        return docTipo switch
        {
            DocTipoCuit => TipoDocumentoEnum.Cuit,
            DocTipoCuil => TipoDocumentoEnum.Cuil,
            DocTipoDni => TipoDocumentoEnum.Dni,
            DocTipoPasaporte => TipoDocumentoEnum.Pasaporte,
            _ => null
        };
    }
}
