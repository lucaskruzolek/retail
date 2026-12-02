namespace Retail.Application.DTOs.Monotributo.Consultas;

/// <summary>Suma de lo facturado en un mes calendario, sin redondear. Solo existen los meses con comprobantes.</summary>
public record IngresoMensualFila(int Anio, int Mes, decimal Importe);
