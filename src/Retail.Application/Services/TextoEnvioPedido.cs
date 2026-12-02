using System.Globalization;
using Retail.Application.DTOs.Pedidos;

namespace Retail.Application.Services;

/// <summary>
/// Compone el texto con que se le manda el pedido al proveedor (copiar o WhatsApp). Función pura: solo los renglones,
/// uno por línea, sin precios (EP-04) ni encabezado, fecha o totales (EP-11). El operador escribe su propio saludo en
/// el chat, así que el texto no repite lo que el proveedor ya sabe.
/// </summary>
public static class TextoEnvioPedido
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

    public static string Componer(PedidoParaEnvioDto pedido)
    {
        ArgumentNullException.ThrowIfNull(pedido);

        return string.Join('\n', pedido.Renglones.Select(ComponerRenglon));
    }

    /// <summary><c>• [AB-123] Cuaderno Rivadavia × 10</c>; sin código, el renglón no lleva corchetes.</summary>
    private static string ComponerRenglon(RenglonPedidoParaEnvioDto renglon)
    {
        var codigo = string.IsNullOrWhiteSpace(renglon.CodigoProveedor) ? string.Empty : $"[{renglon.CodigoProveedor}] ";
        return $"• {codigo}{renglon.Descripcion} × {renglon.Cantidad.ToString(Cultura)}";
    }
}
