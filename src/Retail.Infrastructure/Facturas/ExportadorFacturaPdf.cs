using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Infrastructure.Pdf;

namespace Retail.Infrastructure.Facturas;

/// <summary>
/// Genera la factura en PDF A4 de un comprobante autorizado con QuestPDF (VF-16, RF-33): encabezado con la letra y los
/// datos del emisor, receptor, renglones, totales, CAE y código QR de la RG 4892. No tiene estado, por lo que se
/// registra como Singleton. No usa el logo de ARCA ni marcas de terceros (VF-18).
/// </summary>
public sealed class ExportadorFacturaPdf : IExportadorFacturaPdf
{
    public async Task ExportarAsync(FacturaPdfDto factura, string ruta, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(factura);
        ArgumentException.ThrowIfNullOrWhiteSpace(ruta);

        cancellationToken.ThrowIfCancellationRequested();

        var contenido = ContenidoFacturaPdf.Crear(factura);

        // QuestPDF es síncrono y consume CPU: se saca del hilo de la interfaz (Ley 4), igual que el resto de los exportadores.
        await Task.Run(() => CrearDocumento(contenido).GeneratePdf(ruta), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Compone el documento QuestPDF leyendo solo el modelo intermedio; no conoce el DTO.</summary>
    internal static Document CrearDocumento(ContenidoFacturaPdf contenido)
    {
        ConfiguracionQuestPdf.Inicializar();

        return Document.Create(contenedor =>
        {
            contenedor.Page(pagina =>
            {
                pagina.Size(PageSizes.A4);
                pagina.Margin(1.5f, Unit.Centimetre);
                pagina.DefaultTextStyle(t => t.FontFamily(ConfiguracionQuestPdf.FuenteDelDocumento).FontSize(9));

                pagina.Content().Column(columna =>
                {
                    columna.Spacing(10);
                    columna.Item().Element(c => ComponerEncabezado(c, contenido));
                    columna.Item().Element(c => ComponerReceptor(c, contenido));
                    columna.Item().Element(c => ComponerTabla(c, contenido));
                    columna.Item().Element(c => ComponerTotales(c, contenido));
                    columna.Item().ShowEntire().Element(c => ComponerPie(c, contenido));
                });
            });
        });
    }

    private static void ComponerEncabezado(IContainer contenedor, ContenidoFacturaPdf contenido)
    {
        contenedor.Border(1).BorderColor(Colors.Grey.Medium).Column(columna =>
        {
            columna.Item().BorderBottom(1).BorderColor(Colors.Grey.Medium).PaddingVertical(3)
                .AlignCenter().Text(ContenidoFacturaPdf.TextoOriginal).Bold().FontSize(11);

            columna.Item().Row(fila =>
            {
                fila.RelativeItem().Padding(8).Column(emisor =>
                {
                    emisor.Spacing(3);
                    emisor.Item().Text(contenido.RazonSocial).FontSize(15).Bold();
                    emisor.Item().Text(contenido.DomicilioComercial).FontColor(Colors.Grey.Darken2);
                    emisor.Item().Text(texto =>
                    {
                        texto.Span("Condición frente al IVA: ").FontColor(Colors.Grey.Darken2);
                        texto.Span(contenido.CondicionIvaEmisor).Bold();
                    });
                });

                fila.ConstantItem(64).BorderLeft(1).BorderRight(1).BorderColor(Colors.Grey.Medium)
                    .Padding(4).Column(letra =>
                    {
                        letra.Item().AlignCenter().Text(contenido.Letra).FontSize(34).Bold();
                        letra.Item().AlignCenter().Text(contenido.CodigoComprobante).FontSize(8);
                    });

                fila.RelativeItem().Padding(8).Column(datos =>
                {
                    datos.Spacing(3);
                    datos.Item().Text(contenido.Titulo).FontSize(15).Bold();
                    datos.Item().Text(texto =>
                    {
                        texto.Span("N.º ").FontColor(Colors.Grey.Darken2);
                        texto.Span(contenido.Numero).Bold();
                    });
                    datos.Item().Text(texto =>
                    {
                        texto.Span("Fecha de emisión: ").FontColor(Colors.Grey.Darken2);
                        texto.Span(contenido.FechaEmision).Bold();
                    });
                    datos.Item().Text(texto =>
                    {
                        texto.Span("CUIT: ").FontColor(Colors.Grey.Darken2);
                        texto.Span(contenido.Cuit).Bold();
                    });
                    datos.Item().Text(texto =>
                    {
                        texto.Span("Ingresos Brutos: ").FontColor(Colors.Grey.Darken2);
                        texto.Span(contenido.IngresosBrutos);
                    });
                    datos.Item().Text(texto =>
                    {
                        texto.Span("Inicio de actividades: ").FontColor(Colors.Grey.Darken2);
                        texto.Span(contenido.InicioActividades);
                    });
                });
            });
        });
    }

    private static void ComponerReceptor(IContainer contenedor, ContenidoFacturaPdf contenido)
    {
        contenedor.Border(1).BorderColor(Colors.Grey.Medium).Padding(8).Column(columna =>
        {
            columna.Spacing(3);
            columna.Item().Text(texto =>
            {
                texto.Span("Cliente: ").FontColor(Colors.Grey.Darken2);
                texto.Span(contenido.ReceptorNombre).Bold();
            });
            columna.Item().Text(texto =>
            {
                texto.Span("Documento: ").FontColor(Colors.Grey.Darken2);
                texto.Span(contenido.ReceptorDocumento);
            });
            columna.Item().Text(texto =>
            {
                texto.Span("Condición frente al IVA: ").FontColor(Colors.Grey.Darken2);
                texto.Span(contenido.ReceptorCondicionIva);
            });

            if (contenido.ReceptorDomicilio is not null)
            {
                columna.Item().Text(texto =>
                {
                    texto.Span("Domicilio: ").FontColor(Colors.Grey.Darken2);
                    texto.Span(contenido.ReceptorDomicilio);
                });
            }

            columna.Item().Text(texto =>
            {
                texto.Span("Condición de venta: ").FontColor(Colors.Grey.Darken2);
                texto.Span(contenido.CondicionVenta);
            });
        });
    }

    private static void ComponerTabla(IContainer contenedor, ContenidoFacturaPdf contenido)
    {
        var conBonificacion = contenido.Renglones.Any(r => r.Bonificacion is not null);

        contenedor.Table(tabla =>
        {
            tabla.ColumnsDefinition(c =>
            {
                c.RelativeColumn();
                c.ConstantColumn(38);
                c.ConstantColumn(80);

                if (contenido.DiscriminaIva)
                {
                    c.ConstantColumn(48);
                }

                if (conBonificacion)
                {
                    c.ConstantColumn(70);
                }

                c.ConstantColumn(85);
            });

            tabla.Header(encabezado =>
            {
                encabezado.Cell().Element(CeldaEncabezado).Text("Descripción").Bold();
                encabezado.Cell().Element(CeldaEncabezado).AlignRight().Text("Cant.").Bold();
                encabezado.Cell().Element(CeldaEncabezado).AlignRight().Text("P. unitario").Bold();

                if (contenido.DiscriminaIva)
                {
                    encabezado.Cell().Element(CeldaEncabezado).AlignRight().Text("% IVA").Bold();
                }

                if (conBonificacion)
                {
                    encabezado.Cell().Element(CeldaEncabezado).AlignRight().Text("Bonif.").Bold();
                }

                encabezado.Cell().Element(CeldaEncabezado).AlignRight().Text("Importe").Bold();
            });

            foreach (var renglon in contenido.Renglones)
            {
                tabla.Cell().Element(CeldaCuerpo).Text(renglon.Descripcion);
                tabla.Cell().Element(CeldaCuerpo).AlignRight().Text(renglon.Cantidad);
                tabla.Cell().Element(CeldaCuerpo).AlignRight().Text(renglon.PrecioUnitario);

                if (renglon.Alicuota is not null)
                {
                    tabla.Cell().Element(CeldaCuerpo).AlignRight().Text(renglon.Alicuota);
                }

                if (conBonificacion)
                {
                    tabla.Cell().Element(CeldaCuerpo).AlignRight().Text(renglon.Bonificacion ?? string.Empty);
                }

                tabla.Cell().Element(CeldaCuerpo).AlignRight().Text(renglon.Importe);
            }
        });
    }

    private static void ComponerTotales(IContainer contenedor, ContenidoFacturaPdf contenido)
    {
        contenedor.ShowEntire().Column(columna =>
        {
            columna.Spacing(6);
            columna.Item().AlignRight().Width(250).Column(totales =>
            {
                totales.Spacing(3);

                foreach (var fila in contenido.Totales)
                {
                    if (fila.EsTotal)
                    {
                        totales.Item().BorderTop(1).BorderColor(Colors.Grey.Medium).PaddingTop(3)
                            .Row(f => ComponerFilaTotal(f, fila));
                    }
                    else
                    {
                        totales.Item().Row(f => ComponerFilaTotal(f, fila));
                    }
                }
            });

            if (contenido.LeyendaIvaContenido is not null)
            {
                columna.Item().Text(contenido.LeyendaIvaContenido).FontSize(8).FontColor(Colors.Grey.Darken2);
            }
        });
    }

    private static void ComponerFilaTotal(RowDescriptor fila, FilaTotalFacturaPdf total)
    {
        var tamano = total.EsTotal ? 13 : 9;
        var etiqueta = fila.RelativeItem().Text(total.Etiqueta).FontSize(tamano);
        var importe = fila.AutoItem().Text(total.Importe).FontSize(tamano);

        if (total.EsTotal)
        {
            etiqueta.Bold();
            importe.Bold();
        }
    }

    private static void ComponerPie(IContainer contenedor, ContenidoFacturaPdf contenido)
    {
        contenedor.BorderTop(1).BorderColor(Colors.Grey.Medium).PaddingTop(8).Row(fila =>
        {
            fila.ConstantItem(96).Width(96).Height(96).Image(contenido.ImagenQr).FitArea();

            fila.RelativeItem().PaddingLeft(12).Column(columna =>
            {
                columna.Spacing(3);
                columna.Item().Text(texto =>
                {
                    texto.Span("CAE N.º: ").FontColor(Colors.Grey.Darken2);
                    texto.Span(contenido.Cae).Bold();
                });
                columna.Item().Text(texto =>
                {
                    texto.Span("Fecha de Vto. de CAE: ").FontColor(Colors.Grey.Darken2);
                    texto.Span(contenido.VencimientoCae).Bold();
                });
                columna.Item().PaddingTop(4).Text(contenido.LeyendaAutorizado).FontColor(Colors.Grey.Darken2);
            });
        });
    }

    private static IContainer CeldaEncabezado(IContainer contenedor)
    {
        return contenedor.BorderBottom(1).BorderColor(Colors.Grey.Medium).PaddingVertical(4).PaddingHorizontal(2);
    }

    private static IContainer CeldaCuerpo(IContainer contenedor)
    {
        return contenedor.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(4).PaddingHorizontal(2);
    }
}
