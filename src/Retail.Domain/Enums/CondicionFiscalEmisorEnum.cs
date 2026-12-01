namespace Retail.Domain.Enums;

/// <summary>
/// Condición del comercio emisor frente al IVA (Módulo 5.2, FE-02). Es una regla del comercio compartida por todas las
/// terminales y vive en <see cref="Entities.ConfiguracionComercial"/>: decide si se emiten Facturas A y B o Factura C.
/// </summary>
public enum CondicionFiscalEmisorEnum
{
    /// <summary>Responsable Inscripto: emite Factura A (al cliente Responsable Inscripto) o B (al resto).</summary>
    ResponsableInscripto = 1,

    /// <summary>Monotributista: emite siempre Factura C, sin IVA discriminado.</summary>
    Monotributo = 2
}
