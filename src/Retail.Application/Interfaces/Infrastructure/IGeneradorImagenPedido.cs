using Retail.Application.DTOs.Pedidos;

namespace Retail.Application.Interfaces.Infrastructure;

/// <summary>
/// Dibuja el pedido como imagen para mandarlo al proveedor (EP-09). Devuelve una o más PNG: cada una lleva como máximo
/// 35 renglones (EP-07), porque WhatsApp comprime las imágenes muy altas hasta volverlas ilegibles. No incluye precios
/// (EP-04).
/// </summary>
public interface IGeneradorImagenPedido
{
    Task<IReadOnlyList<byte[]>> GenerarAsync(PedidoParaEnvioDto pedido, CancellationToken cancellationToken = default);
}
