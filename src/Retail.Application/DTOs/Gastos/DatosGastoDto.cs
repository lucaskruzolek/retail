using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Gastos;

/// <summary>
/// Datos que el Gerente carga al registrar un gasto o al corregirlo (G-1 a G-5). Un solo contrato para los dos casos:
/// corregir es volver a enviar los mismos campos, y así se validan con las mismas reglas.
/// </summary>
public record class DatosGastoDto
{
    /// <summary>Día que figura en el comprobante; se compara como día, sin zona horaria (igual que la compra).</summary>
    public required DateTime FechaEmision { get; init; }

    public required decimal Monto { get; init; }

    public required CategoriaGastoEnum Categoria { get; init; }

    public required string Descripcion { get; init; }

    /// <summary><c>FACTURA</c> o <c>REMITO</c> (las mismas constantes de <c>Compra</c>).</summary>
    public required string TipoComprobante { get; init; }

    /// <summary>Obligatorio en una factura; en un remito puede ir vacío.</summary>
    public string? NumeroComprobante { get; init; }

    public int? IdProveedor { get; init; }
}
