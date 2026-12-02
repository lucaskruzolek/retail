using Retail.Application.DTOs.Pedidos;

namespace Retail.Application.Interfaces.Services;

/// <summary>
/// Casos de uso del pedido a proveedor (RF-28) y su contrato de frontera con Compras (RF-29).
/// </summary>
public interface IPedidoService
{
    /// <summary>
    /// Contrato de frontera con Compras, §5.2: pedidos emitidos de todos los proveedores, del más reciente al más antiguo.
    /// </summary>
    Task<IReadOnlyList<PedidoEmitidoDto>> ListarEmitidosAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Contrato de frontera con Compras, §5.2: pedidos emitidos del proveedor, del más reciente al más antiguo.
    /// </summary>
    Task<IReadOnlyList<PedidoEmitidoDto>> ListarEmitidosPorProveedorAsync(int idProveedor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Contrato de frontera con Compras, §5.2: <c>null</c> si el pedido no existe o no está emitido.
    /// </summary>
    Task<PedidoParaCompraDto?> ObtenerParaCompraAsync(int idPedido, CancellationToken cancellationToken = default);

    /// <summary>
    /// Agrega cada ítem al borrador de su proveedor, creándolo si no existe, y guarda todos los borradores en una
    /// única transacción (A-17). Los ítems inexistentes o sin incorporar se omiten e informan; si todos se omiten,
    /// no se guarda nada.
    /// </summary>
    Task<ResultadoAgregarAlPedidoDto> AgregarVariosAlPedidoAsync(AgregarVariosAlPedidoDto dto, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lo que el modal de pedido muestra antes de confirmar el lote: destinos, stock, cantidad ya pedida, fuentes de
    /// cada artículo y omitidos. Con <paramref name="idProveedorPreferido"/>, cada renglón arranca en la fuente de ese
    /// proveedor si el artículo la tiene (Track 4.3, K6).
    /// </summary>
    Task<VistaPreviaPedidoDto> ObtenerVistaPreviaAsync(
        IReadOnlyCollection<int> idsCatalogoProveedor,
        int? idProveedorPreferido = null,
        CancellationToken cancellationToken = default);

    Task<PedidosPaginadosDto> ListarPedidosAsync(ConsultaPedidosDto consulta, CancellationToken cancellationToken = default);

    Task<PedidoDetalleDto?> ObtenerDetalleAsync(int idPedido, CancellationToken cancellationToken = default);

    /// <summary>
    /// El pedido reducido a lo que se manda al proveedor (sin precios, EP-04), o <c>null</c> si no existe. Es lo que el
    /// texto, la imagen y el enlace de WhatsApp leen de la base: no lo que hay en pantalla.
    /// </summary>
    Task<PedidoParaEnvioDto?> ObtenerParaEnvioAsync(int idPedido, CancellationToken cancellationToken = default);

    /// <summary>Dibuja el pedido como una o más PNG de hasta 35 renglones cada una (EP-07), sin precios.</summary>
    Task<IReadOnlyList<byte[]>> GenerarImagenesAsync(PedidoParaEnvioDto pedido, CancellationToken cancellationToken = default);

    /// <summary>Cambia las cantidades de varios renglones del borrador: todas o ninguna, en una transacción.</summary>
    Task CambiarCantidadesAsync(CambiarCantidadesPedidoDto dto, CancellationToken cancellationToken = default);

    Task QuitarRenglonAsync(int idPedido, int idCatalogoProveedor, CancellationToken cancellationToken = default);

    Task EmitirAsync(int idPedido, CancellationToken cancellationToken = default);

    Task CancelarAsync(CancelarPedidoDto dto, CancellationToken cancellationToken = default);
}
