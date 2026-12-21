using Retail.Application.DTOs.Fiscal;
using Retail.Application.DTOs.Monotributo;
using Retail.Domain.Enums;

namespace Retail.Application.Interfaces.Services;

/// <summary>
/// Parámetros comerciales globales del negocio (D-38): hoy, la política de redondeo del precio de venta calculado con el
/// markup. Los comparten todas las terminales porque viven en la base.
/// </summary>
public interface IConfiguracionComercialService
{
    /// <summary>
    /// Política de redondeo vigente. La consulta cualquier operador: la usan las vistas previas de precio de los
    /// formularios de artículos, compras e importación. Si la fila de configuración no existe, rige el valor
    /// predeterminado (<see cref="RedondeoPrecioEnum.EnteroMasCercano"/>).
    /// </summary>
    Task<RedondeoPrecioEnum> ObtenerRedondeoPrecioAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Cambia la política de redondeo. Solo un Gerente. Rige para los próximos recálculos de precio; no reescribe los
    /// precios existentes.
    /// </summary>
    /// <exception cref="Domain.Exceptions.OperacionNoAutorizadaException">El actor no existe, está dado de baja o no es Gerente.</exception>
    /// <exception cref="Domain.Exceptions.DomainException">La política no es válida.</exception>
    Task CambiarRedondeoPrecioAsync(int idActor, RedondeoPrecioEnum redondeo, CancellationToken cancellationToken = default);

    /// <summary>
    /// Markup (en %) con el que se precargan el alta de artículos y la incorporación desde el catálogo del proveedor. Lo
    /// consulta cualquier operador. Si la fila de configuración no existe, rige el valor de fábrica
    /// (<see cref="Domain.Entities.ConfiguracionComercial.PorcentajeGananciaPredeterminadoDeFabrica"/>).
    /// </summary>
    Task<decimal> ObtenerPorcentajeGananciaPredeterminadoAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Cambia el markup predeterminado. Solo un Gerente. Es un valor sugerido: no reescribe los artículos existentes y no
    /// pasa por la política de redondeo, que es solo de precios.
    /// </summary>
    /// <exception cref="Domain.Exceptions.OperacionNoAutorizadaException">El actor no existe, está dado de baja o no es Gerente.</exception>
    /// <exception cref="Domain.Exceptions.DomainException">El porcentaje es negativo o supera el máximo.</exception>
    Task CambiarPorcentajeGananciaPredeterminadoAsync(int idActor, decimal porcentaje, CancellationToken cancellationToken = default);

    /// <summary>
    /// Datos fiscales del comercio (FE-02, FE-03, FE-20). Si la fila de configuración no existe, los valores por
    /// defecto del dominio: sin CUIT, y por lo tanto con la facturación inactiva (FE-31).
    /// </summary>
    Task<DatosFiscalesComercioDto> ObtenerDatosFiscalesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Cambia los datos fiscales del comercio. Solo un Gerente. La condición fiscal y el CUIT no se pueden cambiar
    /// mientras haya comprobantes sin autorizar (FE-04); el tope de consumidor final sí, siempre.
    /// </summary>
    /// <exception cref="Domain.Exceptions.OperacionNoAutorizadaException">El actor no existe, está dado de baja o no es Gerente.</exception>
    /// <exception cref="Domain.Exceptions.DomainException">Hay comprobantes sin autorizar y el cambio toca la condición o el CUIT.</exception>
    /// <exception cref="FluentValidation.ValidationException">Algún dato no es válido.</exception>
    Task CambiarDatosFiscalesAsync(int idActor, CambiarDatosFiscalesDto dto, CancellationToken cancellationToken = default);

    /// <summary>
    /// Perfil del monotributo declarado por el comercio (MM-06), o <c>null</c> si el Gerente todavía no lo cargó. Como
    /// los datos fiscales, la leen las pantallas de Ajustes sin exigir rol; el monitor exige Gerente por su cuenta.
    /// </summary>
    Task<PerfilMonotributoDto?> ObtenerPerfilMonotributoAsync(CancellationToken cancellationToken = default);

    /// <summary>Cambia el perfil del monotributo (la categoría declarada). Solo un Gerente.</summary>
    /// <exception cref="Domain.Exceptions.OperacionNoAutorizadaException">El actor no existe, está dado de baja o no es Gerente.</exception>
    /// <exception cref="FluentValidation.ValidationException">Algún dato no es válido.</exception>
    Task CambiarPerfilMonotributoAsync(int idActor, PerfilMonotributoDto dto, CancellationToken cancellationToken = default);
}
