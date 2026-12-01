namespace Retail.Application.Services;

/// <summary>
/// Tiempo máximo que el cobro espera a ARCA antes de imprimir el comprobante de contingencia (FE-11). Infraestructura
/// lo registra a partir de <c>ArcaSettings:PresupuestoEmisionSegundos</c>: así Aplicación no depende del sistema de
/// opciones ni conoce la sección de configuración del sidecar.
/// </summary>
/// <param name="Duracion">Presupuesto total de la emisión, incluidas la conciliación previa y la solicitud del CAE.</param>
public sealed record PresupuestoEmisionFiscal(TimeSpan Duracion);
