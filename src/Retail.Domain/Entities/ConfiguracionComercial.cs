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

    /// <summary>Markup (en %) con el que arranca un comercio nuevo, igual al que antes estaba fijo en el código.</summary>
    public const decimal PorcentajeGananciaPredeterminadoDeFabrica = 40m;

    /// <summary>Tope del markup predeterminado: evita un valor tipeado por error (por ejemplo, 4000 en lugar de 40).</summary>
    public const decimal PorcentajeGananciaMaximo = 1_000m;

    /// <summary>
    /// Markup (en %) con el que se precargan el alta de artículos y la incorporación desde el catálogo del proveedor (el
    /// usuario puede cambiarlo en cada artículo). Es un valor sugerido: no pasa por la política de redondeo, que solo
    /// aplica a los precios (D-38), y cambiarlo no reescribe los artículos existentes.
    /// </summary>
    public decimal PorcentajeGananciaPredeterminado { get; private set; } = PorcentajeGananciaPredeterminadoDeFabrica;

    /// <summary>Cambia el markup predeterminado.</summary>
    /// <exception cref="DomainException">El valor es negativo o supera <see cref="PorcentajeGananciaMaximo"/>.</exception>
    public void CambiarPorcentajeGananciaPredeterminado(decimal porcentaje)
    {
        if (porcentaje < 0m || porcentaje > PorcentajeGananciaMaximo)
        {
            throw new DomainException(
                $"El porcentaje de ganancia predeterminado debe estar entre 0 y {PorcentajeGananciaMaximo:0}.");
        }

        PorcentajeGananciaPredeterminado = porcentaje;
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

    /// <summary>Largo máximo de la razón social del emisor impresa en la factura.</summary>
    public const int LongitudMaximaRazonSocialEmisor = 150;

    /// <summary>Largo máximo del domicilio comercial del emisor.</summary>
    public const int LongitudMaximaDomicilioComercialEmisor = 200;

    /// <summary>Largo máximo del número de Ingresos Brutos: su formato cambia según la provincia.</summary>
    public const int LongitudMaximaIngresosBrutosEmisor = 20;

    /// <summary>
    /// Política con la que el cobro sugiere si la venta se factura (VF-02). El valor de fábrica es
    /// <see cref="PoliticaFacturacionEnum.SiempreFacturar"/>.
    /// </summary>
    public PoliticaFacturacionEnum PoliticaFacturacion { get; private set; } = PoliticaFacturacionEnum.SiempreFacturar;

    /// <summary>Razón social del emisor, tal como se imprime en la factura (VF-14). Nula hasta que se carga.</summary>
    public string? RazonSocialEmisor { get; private set; }

    /// <summary>Domicilio comercial del emisor (VF-14). Nulo hasta que se carga.</summary>
    public string? DomicilioComercialEmisor { get; private set; }

    /// <summary>Número de Ingresos Brutos del emisor (VF-14). Nulo hasta que se carga.</summary>
    public string? IngresosBrutosEmisor { get; private set; }

    /// <summary>Fecha de inicio de actividades del emisor (VF-14). Nula hasta que se carga.</summary>
    public DateOnly? InicioActividadesEmisor { get; private set; }

    /// <summary>
    /// Indica si están cargados los cuatro datos del emisor que exige el PDF de la factura (VF-15). No bloquea la
    /// emisión: ARCA no los pide.
    /// </summary>
    public bool TieneDatosEmisorCompletos =>
        RazonSocialEmisor is not null
        && DomicilioComercialEmisor is not null
        && IngresosBrutosEmisor is not null
        && InicioActividadesEmisor is not null;

    /// <summary>Cambia la política con la que el cobro sugiere facturar (VF-02).</summary>
    /// <exception cref="DomainException">El valor no es una de las políticas definidas.</exception>
    public void CambiarPoliticaFacturacion(PoliticaFacturacionEnum politica)
    {
        if (!Enum.IsDefined(politica))
        {
            throw new DomainException("La política de facturación no es válida.");
        }

        PoliticaFacturacion = politica;
    }

    /// <summary>
    /// Fija los datos del emisor que lleva la factura en PDF (VF-14). Recorta los espacios y valida todo antes de
    /// asignar. El Dominio no lee el reloj: quien llama informa <paramref name="hoy"/> para validar que el inicio de
    /// actividades no sea futuro.
    /// </summary>
    /// <exception cref="DomainException">Algún dato está vacío, supera su largo máximo o el inicio es una fecha futura.</exception>
    public void CambiarDatosEmisor(
        string razonSocial,
        string domicilioComercial,
        string ingresosBrutos,
        DateOnly inicioActividades,
        DateOnly hoy)
    {
        var razonSocialNormalizada = ExigirTexto(razonSocial, "La razón social", LongitudMaximaRazonSocialEmisor);
        var domicilioNormalizado = ExigirTexto(domicilioComercial, "El domicilio comercial", LongitudMaximaDomicilioComercialEmisor);
        var ingresosBrutosNormalizado = ExigirTexto(ingresosBrutos, "El número de Ingresos Brutos", LongitudMaximaIngresosBrutosEmisor);

        if (inicioActividades > hoy)
        {
            throw new DomainException("La fecha de inicio de actividades no puede ser futura.");
        }

        RazonSocialEmisor = razonSocialNormalizada;
        DomicilioComercialEmisor = domicilioNormalizado;
        IngresosBrutosEmisor = ingresosBrutosNormalizado;
        InicioActividadesEmisor = inicioActividades;
    }

    /// <summary>
    /// Categoría del monotributo en la que está inscripto el comercio (MM-06). Nula hasta que el Gerente carga el perfil.
    /// </summary>
    public char? CategoriaMonotributoDeclarada { get; private set; }

    /// <summary>Indica si el Gerente ya cargó el perfil del monotributo.</summary>
    public bool TienePerfilMonotributo => CategoriaMonotributoDeclarada is not null;

    /// <summary>
    /// Fija la categoría del monotributo en la que está inscripto el comercio (MM-06). Es el único dato del perfil: la
    /// superficie, la energía y los alquileres no se declaran ni se monitorean (MM-26).
    /// </summary>
    /// <exception cref="DomainException">La categoría no está entre A y K.</exception>
    public void CambiarPerfilMonotributo(char categoria)
    {
        var letra = char.ToUpperInvariant(categoria);
        if (!EscalaMonotributo.EsLetraValida(letra))
        {
            throw new DomainException(
                $"La categoría del monotributo debe estar entre {EscalaMonotributo.LetraPrimera} y {EscalaMonotributo.LetraUltima}.");
        }

        CategoriaMonotributoDeclarada = letra;
    }

    private static string ExigirTexto(string? valor, string nombre, int largoMaximo)
    {
        var recortado = valor?.Trim() ?? string.Empty;
        if (recortado.Length == 0)
        {
            throw new DomainException($"{nombre} del emisor es obligatorio.");
        }

        if (recortado.Length > largoMaximo)
        {
            throw new DomainException($"{nombre} del emisor no puede superar los {largoMaximo} caracteres.");
        }

        return recortado;
    }
}
