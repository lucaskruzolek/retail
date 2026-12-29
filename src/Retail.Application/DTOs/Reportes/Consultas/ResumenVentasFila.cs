namespace Retail.Application.DTOs.Reportes.Consultas;

/// <summary>Totales de ventas de un rango, sin redondear. <c>TotalVendido</c> ya es neto de descuento.</summary>
/// <param name="CantidadVentas">Ventas del rango.</param>
/// <param name="TotalVendido">Suma de <c>Venta.Total</c> (ingreso neto).</param>
/// <param name="Descuentos">Suma de los descuentos globales.</param>
/// <param name="CostoTotal">Suma de costo unitario histórico por cantidad de los productos (los servicios no tienen costo calculable).</param>
/// <param name="IngresoServicios">Ingreso neto de los servicios vendidos; está incluido en <paramref name="TotalVendido"/>.</param>
/// <param name="AjustesCuentaCorriente">Diferencia cobrada al liquidar cuentas corrientes a precio actualizado (RF-39). No está en <paramref name="TotalVendido"/>.</param>
public record ResumenVentasFila(
    int CantidadVentas,
    decimal TotalVendido,
    decimal Descuentos,
    decimal CostoTotal,
    decimal IngresoServicios = 0m,
    decimal AjustesCuentaCorriente = 0m);
