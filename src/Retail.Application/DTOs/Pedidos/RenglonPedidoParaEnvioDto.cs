namespace Retail.Application.DTOs.Pedidos;

/// <summary>
/// Un renglón de lo que se le manda al proveedor: código de su catálogo, descripción y cantidad. No lleva precios
/// (EP-04).
/// </summary>
public record class RenglonPedidoParaEnvioDto
{
    public string CodigoProveedor { get; init; } = string.Empty;

    public string Descripcion { get; init; } = string.Empty;

    public int Cantidad { get; init; }
}
