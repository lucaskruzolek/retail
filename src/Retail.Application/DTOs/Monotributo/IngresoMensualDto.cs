namespace Retail.Application.DTOs.Monotributo;

/// <summary>Lo facturado (comprobantes autorizados) en un mes calendario, en la hora argentina (MM-09).</summary>
public record IngresoMensualDto(int Anio, int Mes, decimal Facturado);
