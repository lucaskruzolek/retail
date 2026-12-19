namespace Retail.Domain.Enums;

/// <summary>
/// Rubro de un gasto del negocio (G-3). Lista cerrada y estable: se persiste como texto, igual que
/// <see cref="EstadoPedidoEnum"/>, para que un valor nuevo no dependa de números de orden.
/// </summary>
public enum CategoriaGastoEnum
{
    /// <summary>Tinta, papel, toner, bolsas y todo lo que se consume para trabajar.</summary>
    Insumos = 1,

    /// <summary>Luz, agua, gas, internet y teléfono.</summary>
    ServiciosPublicos = 2,

    /// <summary>Reparaciones y mantenimiento de equipos o del local.</summary>
    Mantenimiento = 3,

    Alquiler = 4,

    /// <summary>Impuestos, tasas y habilitaciones (no incluye la cuota del monotributo).</summary>
    ImpuestosYTasas = 5,

    Publicidad = 6,

    Otros = 7
}
