namespace Retail.Application.DTOs.Ventas;

/// <summary>
/// Estado fiscal de una venta, solo para la lectura (Módulo 5.5, VF-01). Es un enum de Aplicación: el Dominio no lo
/// conoce, porque para él una venta sin comprobante es simplemente eso.
/// </summary>
public enum EstadoFiscalVentaEnum
{
    /// <summary>La venta no tiene comprobante fiscal (no se facturó, o todavía se puede facturar).</summary>
    NoFacturada = 0,

    /// <summary>Tiene comprobante <c>PendienteDeEmision</c>.</summary>
    Pendiente = 1,

    /// <summary>Tiene comprobante <c>Incierto</c>: ARCA todavía no confirmó si lo autorizó.</summary>
    Incierta = 2,

    /// <summary>Tiene comprobante <c>Rechazado</c>.</summary>
    Rechazada = 3,

    /// <summary>Tiene comprobante <c>Autorizado</c>, con su CAE.</summary>
    Autorizada = 4
}
