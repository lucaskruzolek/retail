using Retail.Domain.Common;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.Domain.Entities;

/// <summary>
/// Parámetros comerciales globales del negocio, compartidos por todas las terminales (D-38). Hay una sola fila: la
/// siembra la migración que crea la tabla, como los roles. Vive en la base y no en <c>appsettings.json</c> porque es
/// una regla del comercio y no de un equipo: dos terminales con políticas distintas pondrían precios distintos al mismo
/// artículo.
/// </summary>
public class ConfiguracionComercial : BaseEntity, IAggregateRoot
{
    /// <summary>Identificador de la única fila de configuración (la siembra la migración).</summary>
    public const int IdUnico = 1;

    /// <summary>
    /// Política de redondeo del precio de venta calculado con el markup. Un cambio rige para los próximos recálculos
    /// (alta o edición de un artículo, una compra o una importación que cambie su costo); no reescribe los precios
    /// existentes, porque una modificación masiva de precios debe ser un acto explícito.
    /// </summary>
    public RedondeoPrecioEnum RedondeoPrecio { get; private set; } = RedondeoPrecioEnum.EnteroMasCercano;

    /// <summary>Cambia la política de redondeo del precio de venta.</summary>
    /// <exception cref="DomainException">El valor no es una de las políticas definidas.</exception>
    public void CambiarRedondeoPrecio(RedondeoPrecioEnum redondeo)
    {
        if (!Enum.IsDefined(redondeo))
        {
            throw new DomainException("La política de redondeo de precios no es válida.");
        }

        RedondeoPrecio = redondeo;
    }

    /// <summary>
    /// Importe desde el cual ARCA exige identificar al consumidor final (RG 5700/2025, consolidada por la RG 5866/2026).
    /// Es solo el valor inicial: el tope es editable porque ARCA lo actualiza (FE-20).
    /// </summary>
    public const decimal TopeConsumidorFinalAnonimoPorDefecto = 10_000_000m;

    /// <summary>
    /// Condición del comercio frente al IVA (FE-02). Define qué clase de comprobante emite: A, B o C.
    /// </summary>
    public CondicionFiscalEmisorEnum CondicionFiscalEmisor { get; private set; } = CondicionFiscalEmisorEnum.ResponsableInscripto;

    /// <summary>
    /// CUIT del comercio en su forma canónica de 11 dígitos (FE-03). Es <c>null</c> hasta que el Gerente configura los
    /// datos fiscales: sin él no se puede emitir ningún comprobante.
    /// </summary>
    public string? CuitEmisor { get; private set; }

    /// <summary>Indica si el Gerente ya configuró los datos fiscales del comercio.</summary>
    public bool TieneDatosFiscales => CuitEmisor is not null;

    /// <summary>
    /// Importe de una venta a consumidor final anónimo a partir del cual hay que identificar al cliente (FE-20).
    /// </summary>
    public decimal TopeConsumidorFinalAnonimo { get; private set; } = TopeConsumidorFinalAnonimoPorDefecto;

    /// <summary>
    /// Fija la condición fiscal y el CUIT del comercio (FE-02, FE-03). Valida todo antes de asignar. El bloqueo de FE-04
    /// (no cambiar estos datos si hay comprobantes sin autorizar) lo aplica el servicio de aplicación, porque debe mirar
    /// otros agregados.
    /// </summary>
    /// <exception cref="DomainException">La condición no está definida o el CUIT no es válido.</exception>
    public void CambiarDatosFiscales(CondicionFiscalEmisorEnum condicion, string cuit)
    {
        if (!Enum.IsDefined(condicion))
        {
            throw new DomainException("La condición fiscal del comercio no es válida.");
        }

        var cuitNormalizado = ReglasDocumento.Exigir(TipoDocumentoEnum.Cuit, cuit);

        CondicionFiscalEmisor = condicion;
        CuitEmisor = cuitNormalizado;
    }

    /// <summary>Cambia el tope a partir del cual se exige identificar al consumidor final (FE-20).</summary>
    /// <exception cref="DomainException">El tope no es mayor que cero.</exception>
    public void CambiarTopeConsumidorFinalAnonimo(decimal tope)
    {
        if (tope <= 0m)
        {
            throw new DomainException("El tope para consumidor final anónimo debe ser mayor que cero.");
        }

        TopeConsumidorFinalAnonimo = tope;
    }
}
