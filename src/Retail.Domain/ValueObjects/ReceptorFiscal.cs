using Retail.Domain.Entities;
using Retail.Domain.Enums;

namespace Retail.Domain.ValueObjects;

/// <summary>
/// Foto inmutable de los datos fiscales del receptor al momento de emitir el comprobante (Módulo 5.2). Se copia del
/// cliente en lugar de referenciarlo: si el cliente cambia después su documento o condición, el comprobante ya
/// emitido conserva lo que se informó a ARCA. EF Core lo mapea como <i>owned type</i>. Usa los enums del dominio y no
/// los códigos de ARCA: esa traducción es de la capa anticorrupción.
/// </summary>
public sealed class ReceptorFiscal
{
    // Constructor sin parámetros para EF Core.
    private ReceptorFiscal()
    {
    }

    /// <summary>Tipo de documento; <c>null</c> para el consumidor final anónimo.</summary>
    public TipoDocumentoEnum? TipoDocumento { get; private set; }

    /// <summary>Número de documento en su forma canónica; <c>null</c> para el consumidor final anónimo.</summary>
    public string? NumeroDocumento { get; private set; }

    /// <summary>Condición frente al IVA del receptor.</summary>
    public CondicionIvaEnum CondicionIva { get; private set; }

    /// <summary>Indica que la venta no está asociada a un cliente identificado.</summary>
    public bool EsAnonimo => TipoDocumento is null;

    /// <summary>Copia los datos fiscales del cliente.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="cliente"/> es nulo.</exception>
    public static ReceptorFiscal Desde(Cliente cliente)
    {
        ArgumentNullException.ThrowIfNull(cliente);

        return new ReceptorFiscal
        {
            TipoDocumento = cliente.TipoDocumento,
            NumeroDocumento = cliente.NumeroDocumento,
            CondicionIva = cliente.CondicionIva
        };
    }

    /// <summary>
    /// Consumidor final sin identificar. Devuelve una instancia nueva en cada llamada porque EF Core no admite
    /// compartir una misma instancia <i>owned</i> entre entidades.
    /// </summary>
    public static ReceptorFiscal ConsumidorFinalAnonimo()
    {
        return new ReceptorFiscal
        {
            TipoDocumento = null,
            NumeroDocumento = null,
            CondicionIva = CondicionIvaEnum.ConsumidorFinal
        };
    }
}
