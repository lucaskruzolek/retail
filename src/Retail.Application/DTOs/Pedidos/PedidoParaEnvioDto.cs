using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Pedidos;

/// <summary>
/// Lo mínimo que necesita el envío del pedido al proveedor por texto, imagen o WhatsApp (Track 4.3): solo los renglones, sin precios (EP-04)
/// ni encabezado (EP-11). El proveedor, el teléfono y el estado los usa la pantalla, no el contenido enviado.
/// </summary>
public record class PedidoParaEnvioDto
{
    public int IdPedido { get; init; }

    public string RazonSocialProveedor { get; init; } = string.Empty;

    /// <summary>Teléfono tal como se cargó en el proveedor; <c>null</c> si no tiene.</summary>
    public string? TelefonoProveedor { get; init; }

    public EstadoPedidoEnum Estado { get; init; }

    public IReadOnlyList<RenglonPedidoParaEnvioDto> Renglones { get; init; } = Array.Empty<RenglonPedidoParaEnvioDto>();
}
