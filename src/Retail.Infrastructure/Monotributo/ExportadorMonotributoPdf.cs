using System.Globalization;
using Microsoft.Extensions.Options;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Services.Monotributo;
using Retail.Infrastructure.Hardware;
using Retail.Infrastructure.Pdf;

namespace Retail.Infrastructure.Monotributo;

/// <summary>
/// Genera el PDF A4 del monitor del monotributo con QuestPDF (MM-20): membrete, escala usada, categoría y nivel, los 24
/// meses facturados, los parámetros, la próxima recategorización con su proyección, los controles complementarios y la
/// leyenda de estimación (MM-24). No tiene estado, por lo que se registra como Singleton, y no cierra el
/// <see cref="Stream"/> recibido.
/// </summary>
public sealed class ExportadorMonotributoPdf : IExportadorMonotributoPdf
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

    private readonly TicketPrinterOptions _membrete;

    public ExportadorMonotributoPdf(IOptions<TicketPrinterOptions> opciones)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        _membrete = opciones.Value;
    }

    public async Task ExportarAsync(SituacionMonotributoDto situacion, Stream destino, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(situacion);
        ArgumentNullException.ThrowIfNull(destino);

        if (!destino.CanWrite)
        {
            throw new ArgumentException("El destino de la exportación debe permitir escritura.", nameof(destino));
        }

        cancellationToken.ThrowIfCancellationRequested();

        // QuestPDF es síncrono y consume CPU: se saca del hilo de la interfaz (Ley 4).
        await Task.Run(() => CrearDocumento(situacion, _membrete).GeneratePdf(destino), cancellationToken).ConfigureAwait(false);
    }

    internal static Document CrearDocumento(SituacionMonotributoDto situacion, TicketPrinterOptions membrete)
    {
        ConfiguracionQuestPdf.Inicializar();

        return Document.Create(contenedor =>
        {
            contenedor.Page(pagina =>
            {
                pagina.Size(PageSizes.A4);
                pagina.Margin(2, Unit.Centimetre);
                pagina.DefaultTextStyle(t => t.FontFamily(ConfiguracionQuestPdf.FuenteDelDocumento).FontSize(10));

                pagina.Header().Element(c => ComponerMembrete(c, situacion, membrete));
                pagina.Content().PaddingVertical(12).Column(columna =>
                {
                    columna.Spacing(14);

                    if (!situacion.Aplica || !situacion.HayEscala || situacion.Escala is null)
                    {
                        columna.Item().Text(situacion.Aplica
                            ? "No hay una escala del monotributo vigente: cargala en Ajustes."
                            : "El comercio no está configurado como Monotributista: el monitor no aplica.");
                        return;
                    }

                    columna.Item().Element(c => ComponerResumen(c, situacion, situacion.Escala));
                    columna.Item().Element(c => ComponerParametros(c, situacion));
                    columna.Item().Element(c => ComponerRecategorizacion(c, situacion));
                    columna.Item().Element(c => ComponerControles(c, situacion));
                    columna.Item().Element(c => ComponerMeses(c, situacion));
                });
                pagina.Footer().BorderTop(1).BorderColor(Colors.Grey.Medium).PaddingTop(6)
                    .AlignCenter().Text(TextosMonotributo.LeyendaEstimacion).FontSize(8).FontColor(Colors.Grey.Darken2);
            });
        });
    }

    private static void ComponerMembrete(IContainer contenedor, SituacionMonotributoDto situacion, TicketPrinterOptions membrete)
    {
        contenedor.PaddingBottom(8).BorderBottom(1).BorderColor(Colors.Grey.Medium).Row(fila =>
        {
            fila.RelativeItem().Column(columna =>
            {
                columna.Spacing(2);
                columna.Item().Text(membrete.NombreComercio).FontSize(16).Bold();
                columna.Item().Text(membrete.Direccion).FontColor(Colors.Grey.Darken2);
            });
            fila.AutoItem().Column(columna =>
            {
                columna.Item().AlignRight().Text("Monitor del monotributo").FontSize(13).Bold();
                columna.Item().AlignRight().Text($"Al {Fecha(situacion.Hoy)}").FontColor(Colors.Grey.Darken2);
            });
        });
    }

    private static void ComponerResumen(IContainer contenedor, SituacionMonotributoDto s, EscalaMonotributoDto escala)
    {
        contenedor.Column(columna =>
        {
            columna.Spacing(4);
            columna.Item().Text("Situación").FontSize(12).Bold();
            columna.Item().Text(t =>
            {
                t.Span("Categoría declarada: ").Bold();
                t.Span(s.CategoriaDeclarada?.ToString() ?? "sin cargar");
                t.Span("    Categoría que corresponde: ").Bold();
                t.Span(LetraDe(s.CategoriaCorrespondiente));
            });
            columna.Item().Text(t =>
            {
                t.Span("Nivel: ").Bold();
                t.Span($"{TextosMonotributo.TituloNivel(s.Nivel)}. {TextosMonotributo.ExplicacionNivel(s.Nivel)}");
            });
            columna.Item().Text(t =>
            {
                t.Span("Ingresos de los últimos 12 meses: ").Bold();
                t.Span(Moneda(s.Ingresos12Meses));
                if (s.TienePerfil)
                {
                    t.Span($" de {Moneda(s.TopeCategoriaDeclarada)} ({s.PorcentajeDelTope.ToString("N2", Cultura)} %)");
                }
            });
            columna.Item().Text(t =>
            {
                t.Span("Escala utilizada: ").Bold();
                t.Span($"vigente desde el {Fecha(escala.VigenteDesde)}. Fuente: {escala.Fuente}.");
            });

            if (s.EscalaDesactualizada)
            {
                columna.Item().Text($"Atención: la escala tiene {s.MesesDeAntiguedadEscala} meses de antigüedad.").Bold();
            }

            if (s.HistoriaIncompleta && s.PrimerMesConDatosFiscales is DateOnly desde)
            {
                columna.Item().Text($"Hay datos fiscales desde {desde.ToString("MMMM 'de' yyyy", Cultura)}: los totales de 12 meses pueden estar incompletos.");
            }
        });
    }

    private static void ComponerParametros(IContainer contenedor, SituacionMonotributoDto s)
    {
        contenedor.Column(columna =>
        {
            columna.Spacing(4);
            columna.Item().Text("Parámetros del régimen").FontSize(12).Bold();
            columna.Item().Table(tabla =>
            {
                tabla.ColumnsDefinition(c =>
                {
                    c.RelativeColumn(3);
                    c.RelativeColumn(2);
                    c.RelativeColumn(2);
                });
                tabla.Header(h =>
                {
                    h.Cell().Element(CeldaEncabezado).Text("Parámetro").Bold();
                    h.Cell().Element(CeldaEncabezado).AlignRight().Text("Valor").Bold();
                    h.Cell().Element(CeldaEncabezado).AlignRight().Text("Categoría que exige").Bold();
                });

                foreach (var p in s.Parametros)
                {
                    var nombre = TextosMonotributo.NombreParametro(p.Parametro) + (p.EsLimitante ? " (limitante)" : string.Empty);
                    var exige = p.Excluye ? "Excluido" : p.CategoriaExigida?.ToString() ?? "-";

                    tabla.Cell().Element(CeldaCuerpo).Text(t => EnNegrita(t.Span(nombre), p.EsLimitante));
                    tabla.Cell().Element(CeldaCuerpo).AlignRight().Text(ValorParametro(p));
                    tabla.Cell().Element(CeldaCuerpo).AlignRight().Text(t => EnNegrita(t.Span(exige), p.EsLimitante));
                }
            });
        });
    }

    private static void ComponerRecategorizacion(IContainer contenedor, SituacionMonotributoDto s)
    {
        contenedor.Column(columna =>
        {
            columna.Spacing(4);
            columna.Item().Text("Próxima recategorización").FontSize(12).Bold();
            columna.Item().Text($"Período evaluado: del {Fecha(s.PeriodoDesde)} al {Fecha(s.PeriodoHasta)}. Cierre del semestre: {Fecha(s.CierreSemestre)}. Trámite hasta el {Fecha(s.VencimientoTramite)}.");
            columna.Item().Text($"Facturado en el período: {Moneda(s.AcumuladoPeriodo)}. Proyección al cierre (estimación): {Moneda(s.ProyeccionPeriodo)}. Categoría proyectada: {LetraDe(s.CategoriaProyectada)}.");
        });
    }

    private static void ComponerControles(IContainer contenedor, SituacionMonotributoDto s)
    {
        contenedor.Column(columna =>
        {
            columna.Spacing(4);
            columna.Item().Text("Controles complementarios").FontSize(12).Bold();
            columna.Item().Text($"Cobros electrónicos (12 meses): {Moneda(s.CobrosElectronicos12Meses)}. Vendido sin facturar: {Moneda(s.VendidoSinFacturar12Meses)}."
                + (s.AlertaCoherencia ? " ALERTA: los cobros electrónicos superan lo facturado." : string.Empty));

            if (s.ControlComprasActivo)
            {
                columna.Item().Text($"Compras registradas en Retail (12 meses, sin gastos): {Moneda(s.Compras12Meses)}. Límite: {Moneda(s.LimiteCompras)}."
                    + (s.AlertaCompras ? " ALERTA: alcanzó el límite." : string.Empty));
            }

            columna.Item().Text($"Precio unitario máximo: {Moneda(s.PrecioUnitarioMaximo)}. Artículos que lo superan: {s.CantidadArticulosSobrePrecioMaximo.ToString("N0", Cultura)}.");
        });
    }

    private static void ComponerMeses(IContainer contenedor, SituacionMonotributoDto s)
    {
        contenedor.Column(columna =>
        {
            columna.Spacing(4);
            columna.Item().Text("Ingresos facturados por mes").FontSize(12).Bold();
            columna.Item().Table(tabla =>
            {
                tabla.ColumnsDefinition(c =>
                {
                    c.RelativeColumn();
                    c.ConstantColumn(120);
                });
                tabla.Header(h =>
                {
                    h.Cell().Element(CeldaEncabezado).Text("Mes").Bold();
                    h.Cell().Element(CeldaEncabezado).AlignRight().Text("Facturado").Bold();
                });

                foreach (var mes in s.IngresosMensuales)
                {
                    tabla.Cell().Element(CeldaCuerpo).Text(new DateOnly(mes.Anio, mes.Mes, 1).ToString("MMMM 'de' yyyy", Cultura));
                    tabla.Cell().Element(CeldaCuerpo).AlignRight().Text(Moneda(mes.Facturado));
                }
            });
        });
    }

    private static void EnNegrita(TextSpanDescriptor texto, bool negrita)
    {
        if (negrita)
        {
            texto.Bold();
        }
    }

    private static string LetraDe(ResultadoCategoriaDto? resultado)
    {
        return resultado is null ? "-" : resultado.Excluido ? "Excluido" : resultado.Letra?.ToString() ?? "-";
    }

    private static string ValorParametro(ParametroEvaluadoDto p)
    {
        var unidad = TextosMonotributo.UnidadParametro(p.Parametro);

        return unidad == "$" ? Moneda(p.Valor) : $"{p.Valor.ToString("N0", Cultura)} {unidad}";
    }

    private static string Moneda(decimal importe) => importe.ToString("C0", Cultura);

    private static string Fecha(DateOnly fecha) => fecha.ToString("dd/MM/yyyy", Cultura);

    private static IContainer CeldaEncabezado(IContainer contenedor)
    {
        return contenedor.BorderBottom(1).BorderColor(Colors.Grey.Medium).PaddingVertical(4).PaddingHorizontal(2);
    }

    private static IContainer CeldaCuerpo(IContainer contenedor)
    {
        return contenedor.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(3).PaddingHorizontal(2);
    }
}
