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
    /// Verifica que el receptor sea facturable: sin cliente, el total debe estar por debajo del tope de
    /// identificación (FE-20); y un emisor Responsable Inscripto no puede facturar a un cliente Responsable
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
        if (cliente is null)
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
}
