namespace Retail.Domain.Enums;

/// <summary>
/// Resultado de comparar las compras facturadas de un período con lo facturado en ese período (Módulo 5.7, MM-27). Lo
/// asigna <c>ReglasMonotributo.EvaluarRelacionCompras</c>.
/// </summary>
public enum EstadoRelacionComprasEnum
{
    /// <summary>No hubo ni compras ni facturación en el período.</summary>
    SinMovimiento = 0,

    /// <summary>Las compras no superan el umbral elegido sobre lo facturado.</summary>
    Ok = 1,

    /// <summary>Las compras superan el umbral elegido sobre lo facturado.</summary>
    SuperaUmbral = 2,

    /// <summary>Hubo compras y nada facturado: la relación no se puede calcular y es la señal más fuerte.</summary>
    SinFacturacion = 3
}
