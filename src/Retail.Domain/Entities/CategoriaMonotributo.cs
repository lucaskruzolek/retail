using Retail.Domain.Common;
using Retail.Domain.ValueObjects;

namespace Retail.Domain.Entities;

/// <summary>
/// Una de las once categorías (A a K) de una <see cref="EscalaMonotributo"/>. Entidad interna del agregado: solo se
/// crea y se modifica a través de su raíz, que custodia que los topes sean no decrecientes de A a K (MM-02).
/// </summary>
public class CategoriaMonotributo : BaseEntity
{
    public int IdEscala { get; private set; }

    public EscalaMonotributo? Escala { get; private set; }

    /// <summary>Letra de la categoría, de A a K.</summary>
    public char Letra { get; private set; }

    /// <summary>Ingresos brutos anuales máximos de la categoría, en pesos.</summary>
    public decimal TopeIngresosAnuales { get; private set; }

    /// <summary>Superficie afectada máxima, en metros cuadrados.</summary>
    public decimal SuperficieMaximaM2 { get; private set; }

    /// <summary>Energía eléctrica anual máxima, en kWh.</summary>
    public decimal EnergiaMaximaKwh { get; private set; }

    /// <summary>Alquileres devengados anuales máximos, en pesos.</summary>
    public decimal AlquileresMaximosAnuales { get; private set; }

    protected CategoriaMonotributo() { }

    internal CategoriaMonotributo(ValoresCategoriaMonotributo valores)
    {
        Letra = valores.Letra;
        AsignarValores(valores);
    }

    internal void AsignarValores(ValoresCategoriaMonotributo valores)
    {
        TopeIngresosAnuales = valores.TopeIngresos;
        SuperficieMaximaM2 = valores.SuperficieM2;
        EnergiaMaximaKwh = valores.EnergiaKwh;
        AlquileresMaximosAnuales = valores.Alquileres;
    }
}
