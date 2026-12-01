using System.Diagnostics.CodeAnalysis;

namespace Retail.Domain.Enums;

/// <summary>
/// Tratamiento del artículo frente al IVA (Módulo 5.2, FE-06). Los precios de venta son finales (IVA incluido): el
/// tratamiento solo determina cómo se desglosa el importe en el comprobante fiscal. "Exento" no es una alícuota del
/// 0 %: ARCA lo informa en un campo propio (<c>ImpOpEx</c>) y no en el detalle de alícuotas. La traducción a los
/// códigos de ARCA vive en la capa anticorrupción (<c>ArcaClient</c>), no en el dominio.
/// </summary>
public enum TratamientoIvaEnum
{
    /// <summary>Alícuota general del 21 %: útiles, papelería y el caso por defecto.</summary>
    Gravado21 = 1,

    /// <summary>Alícuota reducida del 10,5 %.</summary>
    [SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "10_5 expresa 10,5 %; el nombre lo fija el plan del módulo (FE-06).")]
    Gravado10_5 = 2,

    /// <summary>Exento de IVA, por ejemplo los libros (Ley de IVA, art. 7).</summary>
    Exento = 3
}
