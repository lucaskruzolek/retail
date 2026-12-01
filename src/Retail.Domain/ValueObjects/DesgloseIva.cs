using Retail.Domain.Common;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.Domain.ValueObjects;

/// <summary>
/// Desglose del importe de una venta en neto gravado, IVA y exento (Módulo 5.2, FE-06/FE-07). Los precios son finales
/// (IVA incluido), así que el neto se obtiene dividiendo y el IVA es la diferencia: el total nunca se altera y la
/// suma <c>neto + IVA + exento = total</c> cierra siempre al centavo.
/// </summary>
public sealed class DesgloseIva
{
    private DesgloseIva(
        decimal importeNetoGravado,
        decimal importeIva,
        decimal importeExento,
        decimal importeTotal,
        IReadOnlyList<AlicuotaDesglosada> alicuotas)
    {
        ImporteNetoGravado = importeNetoGravado;
        ImporteIva = importeIva;
        ImporteExento = importeExento;
        ImporteTotal = importeTotal;
        Alicuotas = alicuotas;
    }

    /// <summary>Neto gravado. En Factura C es el total completo.</summary>
    public decimal ImporteNetoGravado { get; }

    /// <summary>IVA total. Cero en Factura C.</summary>
    public decimal ImporteIva { get; }

    /// <summary>Importe de renglones exentos. Cero en Factura C.</summary>
    public decimal ImporteExento { get; }

    /// <summary>Total del comprobante: suma de renglones menos descuento.</summary>
    public decimal ImporteTotal { get; }

    /// <summary>Una fila por tratamiento gravado presente (sin el exento). Vacía en Factura C.</summary>
    public IReadOnlyList<AlicuotaDesglosada> Alicuotas { get; }

    /// <summary>
    /// Calcula el desglose. El descuento se prorratea entre los grupos por tratamiento en proporción a su subtotal;
    /// el residuo de redondeo se asigna al grupo de mayor subtotal (empate: el de menor valor del enum) para que la
    /// suma de los grupos sea exactamente <c>suma de renglones − descuento</c>.
    /// </summary>
    /// <exception cref="DomainException">Los datos no son válidos.</exception>
    public static DesgloseIva Calcular(
        IEnumerable<RenglonGravable> renglones,
        decimal descuento,
        TipoComprobanteFiscalEnum tipo)
    {
        ArgumentNullException.ThrowIfNull(renglones);

        var lista = renglones.ToList();
        if (lista.Count == 0)
        {
            throw new DomainException("El desglose de IVA requiere al menos un renglón.");
        }

        if (!Enum.IsDefined(tipo))
        {
            throw new DomainException("El tipo de comprobante no es válido.");
        }

        if (lista.Any(r => r.Subtotal < 0m))
        {
            throw new DomainException("El subtotal de un renglón no puede ser negativo.");
        }

        foreach (var renglon in lista)
        {
            // Valida que el tratamiento esté definido.
            ReglasComprobanteFiscal.PorcentajeIva(renglon.Tratamiento);
        }

        var subtotalTotal = lista.Sum(r => r.Subtotal);
        if (descuento < 0m || descuento > subtotalTotal)
        {
            throw new DomainException("El descuento debe estar entre cero y el subtotal de los renglones.");
        }

        var total = subtotalTotal - descuento;
        if (total <= 0m)
        {
            throw new DomainException("El total del comprobante debe ser mayor que cero.");
        }

        if (tipo == TipoComprobanteFiscalEnum.FacturaC)
        {
            return new DesgloseIva(total, 0m, 0m, total, []);
        }

        var grupos = lista
            .GroupBy(r => r.Tratamiento)
            .Select(g => new { Tratamiento = g.Key, Subtotal = g.Sum(r => r.Subtotal) })
            .OrderBy(g => (int)g.Tratamiento)
            .ToList();

        var descuentos = grupos
            .Select(g => ReglasMonetarias.Redondear(descuento * g.Subtotal / subtotalTotal))
            .ToArray();

        var residuo = descuento - descuentos.Sum();
        var indiceMayor = 0;
        for (var i = 1; i < grupos.Count; i++)
        {
            if (grupos[i].Subtotal > grupos[indiceMayor].Subtotal)
            {
                indiceMayor = i;
            }
        }

        descuentos[indiceMayor] += residuo;

        decimal neto = 0m;
        decimal iva = 0m;
        decimal exento = 0m;
        var alicuotas = new List<AlicuotaDesglosada>();

        for (var i = 0; i < grupos.Count; i++)
        {
            var totalGrupo = grupos[i].Subtotal - descuentos[i];
            if (grupos[i].Tratamiento == TratamientoIvaEnum.Exento)
            {
                exento += totalGrupo;
                continue;
            }

            var netoGrupo = ReglasMonetarias.Redondear(
                totalGrupo / (1m + ReglasComprobanteFiscal.PorcentajeIva(grupos[i].Tratamiento)));
            var ivaGrupo = totalGrupo - netoGrupo;
            neto += netoGrupo;
            iva += ivaGrupo;
            alicuotas.Add(new AlicuotaDesglosada(grupos[i].Tratamiento, netoGrupo, ivaGrupo));
        }

        return new DesgloseIva(neto, iva, exento, total, alicuotas);
    }
}
