using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.Domain.Common;

/// <summary>
/// Reglas puras de la facturación electrónica (Módulo 5.2). No conocen los códigos de ARCA: la traducción a
/// <c>CbteTipo</c>, <c>DocTipo</c> o <c>AlicIva</c> vive en la capa anticorrupción (<c>ArcaClient</c>).
/// </summary>
public static class ReglasComprobanteFiscal
{
    /// <summary>Menor punto de venta que admite ARCA.</summary>
    public const int PuntoVentaMinimo = 1;

    /// <summary>Mayor punto de venta que admite ARCA (cinco dígitos).</summary>
    public const int PuntoVentaMaximo = 99999;

    /// <summary>
    /// Verifica que el punto de venta esté en el rango que admite ARCA. Lo usan la terminal, que tiene asignado un
    /// punto de venta propio (FE-10), y el comprobante, que lo fija al crearse.
    /// </summary>
    /// <exception cref="DomainException">El punto de venta está fuera de rango.</exception>
    public static int ExigirPuntoVenta(int puntoVenta)
    {
        if (puntoVenta < PuntoVentaMinimo || puntoVenta > PuntoVentaMaximo)
        {
            throw new DomainException(
                $"El punto de venta debe estar entre {PuntoVentaMinimo} y {PuntoVentaMaximo}.");
        }

        return puntoVenta;
    }

    /// <summary>
    /// Tipo de factura según el emisor y la condición del receptor (FE-05). Pendiente de confirmar con el contador:
    /// el caso del receptor monotributista, hoy tratado como Factura B.
    /// </summary>
    /// <exception cref="DomainException">Algún enum no está definido.</exception>
    public static TipoComprobanteFiscalEnum DeterminarTipo(
        CondicionFiscalEmisorEnum emisor,
        CondicionIvaEnum condicionReceptor)
    {
        if (!Enum.IsDefined(condicionReceptor))
        {
            throw new DomainException("La condición frente al IVA del receptor no es válida.");
        }

        return emisor switch
        {
            CondicionFiscalEmisorEnum.Monotributo => TipoComprobanteFiscalEnum.FacturaC,
            CondicionFiscalEmisorEnum.ResponsableInscripto => condicionReceptor == CondicionIvaEnum.ResponsableInscripto
                ? TipoComprobanteFiscalEnum.FacturaA
                : TipoComprobanteFiscalEnum.FacturaB,
            _ => throw new DomainException("La condición fiscal del emisor no es válida.")
        };
    }

    /// <summary>Porcentaje de IVA (como fracción) de un tratamiento; cero para el exento.</summary>
    /// <exception cref="DomainException">El tratamiento no está definido.</exception>
    public static decimal PorcentajeIva(TratamientoIvaEnum tratamiento)
    {
        return tratamiento switch
        {
            TratamientoIvaEnum.Gravado21 => 0.21m,
            TratamientoIvaEnum.Gravado10_5 => 0.105m,
            TratamientoIvaEnum.Exento => 0m,
            _ => throw new DomainException("El tratamiento de IVA no es válido.")
        };
    }

    /// <summary>
    /// Verifica que el receptor sea facturable: sin cliente, o con un cliente sin documento, el total debe estar por
    /// debajo del tope de identificación (FE-20); y un emisor Responsable Inscripto no puede facturar a un cliente Responsable
    /// Inscripto sin CUIT (FE-21, cubre clientes cargados antes de esa invariante).
    /// </summary>
    /// <exception cref="ReceptorNoIdentificadoException">Sin cliente y el total alcanza el tope.</exception>
    /// <exception cref="DomainException">Cliente Responsable Inscripto sin CUIT.</exception>
    public static void ExigirIdentificacionDelReceptor(
        CondicionFiscalEmisorEnum emisor,
        decimal total,
        decimal topeConsumidorFinalAnonimo,
        Cliente? cliente)
    {
        // Un cliente sin documento tampoco identifica al receptor: cargarlo no puede esquivar el tope (FE-20).
        if (cliente is null || cliente.NumeroDocumento is null)
        {
            if (total >= topeConsumidorFinalAnonimo)
            {
                throw new ReceptorNoIdentificadoException(total, topeConsumidorFinalAnonimo);
            }

            return;
        }

        if (emisor == CondicionFiscalEmisorEnum.ResponsableInscripto
            && cliente.CondicionIva == CondicionIvaEnum.ResponsableInscripto
            && cliente.TipoDocumento != TipoDocumentoEnum.Cuit)
        {
            throw new DomainException(
                $"El cliente {cliente.RazonSocialONombre} es Responsable Inscripto: complete su CUIT para poder facturarle.");
        }
    }

    /// <summary>
    /// Sugerencia del check <i>Facturar</i> del cobro (Módulo 5.5, VF-03). Con <c>SiempreFacturar</c>, siempre. Con
    /// <c>SegunMedioDePago</c>, se sugiere facturar si algún pago no es en efectivo ni por transferencia o QR; así los
    /// pagos con tarjeta y los mixtos quedan marcados. Una venta cargada entera en cuenta corriente nunca se sugiere: se
    /// factura al liquidarla (LQ-20). Un receptor Responsable
    /// Inscripto siempre se factura, porque necesita el comprobante para su crédito fiscal. Sin pagos todavía, la
    /// sugerencia es conservadora: facturar. Con <c>Manual</c>, nunca se sugiere: decide el cajero.
    /// </summary>
    public static bool SugerirFacturacion(
        PoliticaFacturacionEnum politica,
        IEnumerable<MedioPagoEnum> medios,
        CondicionIvaEnum? condicionReceptor)
    {
        ArgumentNullException.ThrowIfNull(medios);

        if (politica == PoliticaFacturacionEnum.Manual)
        {
            return false;
        }

        var lista = medios.ToList();

        // LQ-20: lo cargado entero en la cuenta corriente se factura junto al liquidarla (RF-39).
        if (lista.Count > 0 && lista.All(m => m == MedioPagoEnum.CuentaCorriente))
        {
            return false;
        }

        if (politica == PoliticaFacturacionEnum.SiempreFacturar
            || condicionReceptor == CondicionIvaEnum.ResponsableInscripto)
        {
            return true;
        }

        return lista.Count == 0
            || lista.Any(m => m is not (MedioPagoEnum.Efectivo or MedioPagoEnum.TransferenciaQr));
    }
}
