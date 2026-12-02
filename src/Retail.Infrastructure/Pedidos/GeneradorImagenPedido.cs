using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Retail.Application.DTOs.Pedidos;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Infrastructure.Pdf;

namespace Retail.Infrastructure.Pedidos;

/// <summary>
/// Dibuja el pedido como PNG con QuestPDF (EP-09): solo la tabla Código · Descripción · Cantidad, sin precios (EP-04)
/// ni membrete, número, proveedor, fecha o totales (EP-11). Cada imagen lleva hasta <see cref="RenglonesPorImagen"/> renglones (EP-07).
/// No tiene estado, por lo que se registra como Singleton.
/// </summary>
/// <remarks>
/// Cada tramo es un documento de una página de ancho fijo y alto continuo (<c>ContinuousSize</c>): la página crece
/// hasta abarcar el contenido, sin cortes ni márgenes sobrantes. El ancho es de 540 pt y se rasteriza a 144 dpi, que da
/// 1080 px: se lee bien en el celular y WhatsApp no necesita recomprimirla.
/// </remarks>
public sealed class GeneradorImagenPedido : IGeneradorImagenPedido
{
    public const int RenglonesPorImagen = 35;

    // 540 pt a 144 dpi = 1080 px de ancho.
    internal const float AnchoEnPuntos = 540f;
    internal const int DpiDeRaster = 144;

    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

    public async Task<IReadOnlyList<byte[]>> GenerarAsync(PedidoParaEnvioDto pedido, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        cancellationToken.ThrowIfCancellationRequested();

        // QuestPDF es síncrono y consume CPU: se saca del hilo de la interfaz (Ley 4), igual que los exportadores de PDF.
        return await Task.Run(() => Generar(pedido, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Parte los renglones en tramos de <see cref="RenglonesPorImagen"/>. Un pedido sin renglones da un único tramo
    /// vacío, para que igual salga una imagen con la tabla vacía.
    /// </summary>
    internal static IReadOnlyList<IReadOnlyList<RenglonPedidoParaEnvioDto>> DividirEnTramos(
        IReadOnlyList<RenglonPedidoParaEnvioDto> renglones)
    {
        ArgumentNullException.ThrowIfNull(renglones);

        if (renglones.Count == 0)
        {
            return [Array.Empty<RenglonPedidoParaEnvioDto>()];
        }

        return renglones.Chunk(RenglonesPorImagen)
            .Select(tramo => (IReadOnlyList<RenglonPedidoParaEnvioDto>)tramo)
            .ToList();
    }

    private static List<byte[]> Generar(PedidoParaEnvioDto pedido, CancellationToken cancellationToken)
    {
        ConfiguracionQuestPdf.Inicializar();

        var tramos = DividirEnTramos(pedido.Renglones);
        var imagenes = new List<byte[]>(tramos.Count);

        for (var i = 0; i < tramos.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Con varias imágenes se numeran, para que el proveedor sepa si le falta alguna
            var etiquetaImagen = tramos.Count > 1 ? $"Imagen {i + 1} de {tramos.Count}" : null;

            var documento = CrearDocumento(tramos[i], etiquetaImagen);

            var generadas = documento.GenerateImages(new ImageGenerationSettings
            {
                ImageFormat = ImageFormat.Png,
                RasterDpi = DpiDeRaster
            });

            imagenes.Add(generadas.Single());
        }

        return imagenes;
    }

    private static Document CrearDocumento(IReadOnlyList<RenglonPedidoParaEnvioDto> renglones, string? etiquetaImagen)
    {
        return Document.Create(contenedor =>
        {
            contenedor.Page(pagina =>
            {
                pagina.ContinuousSize(AnchoEnPuntos);
                pagina.Margin(28);
                pagina.PageColor(Colors.White);
                pagina.DefaultTextStyle(t => t.FontFamily(ConfiguracionQuestPdf.FuenteDelDocumento).FontSize(13));

                pagina.Content().Column(columna =>
                {
                    columna.Spacing(10);

                    if (etiquetaImagen is not null)
                    {
                        columna.Item().AlignRight().Text(etiquetaImagen).FontSize(12).FontColor(Colors.Grey.Darken2);
                    }

                    columna.Item().Element(c => ComponerTabla(c, renglones));
                });
            });
        });
    }

    private static void ComponerTabla(IContainer contenedor, IReadOnlyList<RenglonPedidoParaEnvioDto> renglones)
    {
        contenedor.Table(tabla =>
        {
            tabla.ColumnsDefinition(c =>
            {
                c.ConstantColumn(110);
                c.RelativeColumn();
                c.ConstantColumn(70);
            });

            tabla.Header(encabezado =>
            {
                encabezado.Cell().Element(CeldaEncabezado).Text("Código").Bold();
                encabezado.Cell().Element(CeldaEncabezado).Text("Descripción").Bold();
                encabezado.Cell().Element(CeldaEncabezado).AlignRight().Text("Cantidad").Bold();
            });

            foreach (var renglon in renglones)
            {
                tabla.Cell().Element(CeldaCuerpo).Text(renglon.CodigoProveedor).FontColor(Colors.Grey.Darken2);
                tabla.Cell().Element(CeldaCuerpo).Text(renglon.Descripcion);
                tabla.Cell().Element(CeldaCuerpo).AlignRight().Text(renglon.Cantidad.ToString(Cultura)).Bold();
            }
        });
    }

    private static IContainer CeldaEncabezado(IContainer contenedor)
    {
        return contenedor.BorderBottom(1).BorderColor(Colors.Grey.Darken1).PaddingVertical(5).PaddingHorizontal(3);
    }

    private static IContainer CeldaCuerpo(IContainer contenedor)
    {
        return contenedor.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten1).PaddingVertical(6).PaddingHorizontal(3);
    }
}
