namespace Retail.Application.DTOs.Monotributo.Consultas;

/// <summary>Suma de un importe en un día del comercio, sin redondear. Solo existen los días con datos.</summary>
/// <param name="Dia">Día del comprobante (no un instante UTC).</param>
/// <param name="Importe">Suma del día.</param>
public record ImporteDiarioFila(DateOnly Dia, decimal Importe);
