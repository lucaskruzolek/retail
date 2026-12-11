using System.Windows.Media;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.Painting.Effects;
using SkiaSharp;

namespace Retail.App.ViewModels.Reportes;

/// <summary>
/// Arma las series y los ejes de LiveCharts de los gráficos de la pantalla. Reproduce las decisiones del PDF (D-22,
/// D-26) para que pantalla y documento se vean igual: una sola serie en carmín, líneas sin suavizar, barras
/// horizontales con el primer elemento arriba, ejes de valores desde cero y números en es-AR.
/// </summary>
public static class ConstructorGraficos
{
    /// <summary>
    /// Máximo de barras del gráfico del tablero (170 px de alto): con más, los nombres se encimarían. El PDF tiene lugar
    /// para 15; la pantalla muestra menos y la grilla, todas las filas.
    /// </summary>
    public const int MaximoBarrasTablero = 5;

    /// <summary>Máximo de barras de los gráficos de los reportes, que ocupan el 30 % del ancho.</summary>
    public const int MaximoBarrasReporte = 8;

    /// <summary>Largo máximo de una etiqueta de barra del tablero, con el "…" incluido.</summary>
    public const int LargoMaximoEtiqueta = 24;

    /// <summary>
    /// Largo máximo de una etiqueta de barra en los gráficos de los reportes (30 % del ancho): con más, las etiquetas
    /// dejan sin lugar al área de barras y los números del eje se encíman.
    /// </summary>
    public const int LargoEtiquetaReporte = 16;

    /// <summary>Máximo de etiquetas del eje horizontal de la línea del tablero; los puntos siguen siendo todos.</summary>
    public const int MaximoEtiquetasLinea = 6;

    // Cantidad de separadores que se busca en un eje de valores: en barras horizontales el eje es el ancho del gráfico
    // (30 % de la pantalla) y un importe compacto como "25 M" ocupa unos 30 px, así que se piden menos para que las etiquetas no se encimen.
    private const int SeparadoresEnLineas = 4;
    private const int SeparadoresEnBarras = 2;

    // Tamaño de las etiquetas de los ejes: más chico que el predeterminado para que entren en un gráfico angosto.
    private const double TamanoTexto = 12;

    // Fracción del máximo que se suma al eje de una barra para que entre la etiqueta de valor de la más larga. Se dimensiona
    // para el panel más angosto (gráfico de los reportes, 30 % del ancho): "303,4 mil" necesita ~26 % del área de trazado.
    private const double MargenEtiquetaBarra = 0.35;

    // Múltiplos "redondos" de una potencia de diez para el paso de un eje.
    private static readonly double[] s_multiplos = [1d, 2d, 2.5d, 5d, 10d];

    // Respaldo para cuando no hay recursos de aplicación (pruebas): los mismos valores de Styles/Colors.xaml.
    private static readonly SKColor s_marcaPorDefecto = new(0x9D, 0x0F, 0x33); // PrimaryBrush
    private static readonly SKColor s_grillaPorDefecto = new(0xE4, 0xE4, 0xE7); // SurfaceBorderBrush
    private static readonly SKColor s_textoPorDefecto = new(0x52, 0x52, 0x5B); // TextSecondaryBrush
    private static readonly SKColor s_fondoPorDefecto = new(0xFF, 0xFF, 0xFF); // SurfaceCardBrush

    /// <summary>
    /// Gráfico de una línea sin suavizar ni relleno, con un punto por etiqueta. Con <paramref name="ultimoPuntoParcial"/>
    /// el último período todavía está en curso (incluye hoy): el tramo que llega a él va punteado y su punto, hueco,
    /// para que una jornada a medias no se lea como una caída de las ventas.
    /// </summary>
    public static GraficoPantalla Lineas(
        string nombreSerie,
        IReadOnlyList<string> etiquetas,
        IReadOnlyList<decimal> valores,
        bool ultimoPuntoParcial = false)
    {
        ArgumentNullException.ThrowIfNull(etiquetas);
        ArgumentNullException.ThrowIfNull(valores);

        if (valores.Count == 0)
        {
            return GraficoPantalla.Vacio;
        }

        var colores = LeerColores();
        var datos = valores.Select(v => (double)v).ToArray();

        // Con un solo punto no hay tramo que puntear: se dibuja como un período completo.
        var hayTramoParcial = ultimoPuntoParcial && datos.Length >= 2;

        var serie = new LineSeries<double>
        {
            Name = nombreSerie,
            Values = hayTramoParcial ? datos[..^1] : datos,
            Stroke = new SolidColorPaint(colores.Marca, 2),
            GeometrySize = 8,
            GeometryStroke = new SolidColorPaint(colores.Marca, 2),
            GeometryFill = new SolidColorPaint(colores.Marca),

            // Sin suavizado: una curva inventaría valores entre dos puntos (D-22).
            LineSmoothness = 0,
            Fill = null,

            // Encima del tramo parcial: el punto relleno del anteúltimo período tapa el hueco de la serie punteada.
            ZIndex = 1
        };

        ISeries[] series = hayTramoParcial
            ? [serie, CrearTramoParcial(nombreSerie, datos, colores)]
            : [serie];

        var ejeCategorias = new Axis
        {
            // Con a lo sumo seis etiquetas entran horizontales, sin rotar. LiveCharts ignora un paso mayor a 1 en un eje de
            // etiquetas, así que se muestra una de cada ceil(n / 6) (con 15 fechas: una cada tres) y las demás quedan en
            // blanco; la línea conserva todos sus puntos.
            Labels = EtiquetasEspaciadas(etiquetas, MaximoEtiquetasLinea),
            LabelsPaint = new SolidColorPaint(colores.Texto),
            TextSize = TamanoTexto,
            LabelsRotation = 0,
            MinStep = 1,
            ForceStepToMin = true
        };

        return new GraficoPantalla(series, [ejeCategorias], [CrearEjeValores(datos, colores, esBarra: false)]);
    }

    /// <summary>
    /// Tramo punteado entre el anteúltimo y el último punto. Usa puntos con X explícita (el índice de la etiqueta) para
    /// ubicarse sobre el mismo eje de categorías que la serie principal sin repetir los valores anteriores.
    /// </summary>
    private static LineSeries<ObservablePoint> CrearTramoParcial(string nombreSerie, double[] datos, ColoresGrafico colores)
    {
        return CrearTramoParcial(nombreSerie, datos, colores.Marca, colores.Fondo);
    }

    /// <summary>Igual que el tramo de la serie principal, en el color de cualquier serie (MM-27).</summary>
    private static LineSeries<ObservablePoint> CrearTramoParcial(string nombreSerie, double[] datos, SKColor trazo, SKColor fondo)
    {
        var ultimo = datos.Length - 1;

        return new LineSeries<ObservablePoint>
        {
            Name = $"{nombreSerie} (período en curso)",
            Values =
            [
                new ObservablePoint(ultimo - 1, datos[ultimo - 1]),
                new ObservablePoint(ultimo, datos[ultimo])
            ],
            Stroke = new SolidColorPaint(trazo, 2) { PathEffect = new DashEffect([6f, 4f]) },
            GeometrySize = 8,
            GeometryStroke = new SolidColorPaint(trazo, 2),

            // Punto hueco: el relleno es el fondo de la tarjeta.
            GeometryFill = new SolidColorPaint(fondo),
            LineSmoothness = 0,
            Fill = null,
            ZIndex = 0
        };
    }

    /// <summary>
    /// Gráfico de barras horizontales con el primer elemento arriba. LiveCharts dibuja el índice 0 abajo, así que se
    /// invierte el orden de etiquetas y valores. Toma como máximo <paramref name="maximoBarras"/> elementos.
    /// </summary>
    public static GraficoPantalla BarrasHorizontales(
        string nombreSerie,
        IReadOnlyList<string> etiquetas,
        IReadOnlyList<decimal> valores,
        int maximoBarras,
        int largoEtiqueta = LargoMaximoEtiqueta)
    {
        ArgumentNullException.ThrowIfNull(etiquetas);
        ArgumentNullException.ThrowIfNull(valores);

        var cantidad = Math.Min(Math.Min(etiquetas.Count, valores.Count), maximoBarras);
        if (cantidad == 0)
        {
            return GraficoPantalla.Vacio;
        }

        var colores = LeerColores();
        var datos = valores.Take(cantidad).Select(v => (double)v).ToArray();
        var maximoAbsoluto = datos.Select(Math.Abs).Max();
        var soloEnteros = datos.All(v => v == Math.Floor(v));

        var serie = new RowSeries<double>
        {
            Name = nombreSerie,
            Values = datos.Reverse().ToArray(),
            Fill = new SolidColorPaint(colores.Marca),

            // Valor al final de cada barra, en el mismo formato compacto que el eje: con pocas barras se lee el dato
            // directamente en lugar de estimarlo contra separadores lejanos.
            DataLabelsPaint = new SolidColorPaint(colores.Texto),
            DataLabelsSize = TamanoTexto,
            DataLabelsPosition = DataLabelsPosition.Right,
            DataLabelsFormatter = punto => FormatoReporte.EtiquetaEje(punto.Model, maximoAbsoluto, soloEnteros)
        };

        var ejeCategorias = new Axis
        {
            Labels = etiquetas.Take(cantidad).Reverse().Select(e => Truncar(e, largoEtiqueta)).ToArray(),
            LabelsPaint = new SolidColorPaint(colores.Texto),
            TextSize = TamanoTexto,
            MinStep = 1,
            ForceStepToMin = true
        };

        return new GraficoPantalla([serie], [CrearEjeValores(datos, colores, esBarra: true)], [ejeCategorias]);
    }

    /// <summary>
    /// Barras verticales de una magnitud por período (los ingresos facturados de cada mes) con, opcionalmente, una línea
    /// horizontal punteada de referencia (el tope mensual equivalente). Una sola serie de barras en carmín, como el resto
    /// de los gráficos; la referencia va en el gris de los textos para no competir con los datos. El eje de valores
    /// arranca en cero e incluye la línea, de modo que nunca queda fuera del gráfico. Con a lo sumo
    /// <paramref name="maximoEtiquetas"/> etiquetas en el eje horizontal; las barras conservan todos los períodos.
    /// </summary>
    public static GraficoPantalla BarrasConReferencia(
        string nombreSerie,
        IReadOnlyList<string> etiquetas,
        IReadOnlyList<decimal> valores,
        decimal? referencia,
        string nombreReferencia,
        int maximoEtiquetas = 12)
    {
        ArgumentNullException.ThrowIfNull(etiquetas);
        ArgumentNullException.ThrowIfNull(valores);

        if (valores.Count == 0)
        {
            return GraficoPantalla.Vacio;
        }

        var colores = LeerColores();
        var datos = valores.Select(v => (double)v).ToArray();

        var series = new List<ISeries>
        {
            new ColumnSeries<double>
            {
                Name = nombreSerie,
                Values = datos,
                Fill = new SolidColorPaint(colores.Marca),
                Rx = 3,
                Ry = 3,
                MaxBarWidth = 28,
                YToolTipLabelFormatter = punto => FormatoReporte.MonedaSinCentavos((decimal)punto.Model)
            }
        };

        var escala = datos.AsEnumerable();
        if (referencia is > 0)
        {
            var linea = (double)referencia.Value;
            series.Add(new LineSeries<double>
            {
                Name = nombreReferencia,
                Values = Enumerable.Repeat(linea, datos.Length).ToArray(),
                Stroke = new SolidColorPaint(colores.Texto, 2) { PathEffect = new DashEffect([6f, 4f]) },
                GeometrySize = 0,
                GeometryStroke = null,
                GeometryFill = null,
                LineSmoothness = 0,
                Fill = null,
                ZIndex = 1,
                YToolTipLabelFormatter = punto => FormatoReporte.MonedaSinCentavos((decimal)punto.Model)
            });
            escala = escala.Append(linea);
        }

        var ejeMeses = new Axis
        {
            Labels = EtiquetasEspaciadas(etiquetas, maximoEtiquetas),
            LabelsPaint = new SolidColorPaint(colores.Texto),
            TextSize = TamanoTexto,
            LabelsRotation = 0,
            MinStep = 1,
            ForceStepToMin = true
        };

        return new GraficoPantalla(series.ToArray(), [ejeMeses], [CrearEjeValores(escala.ToArray(), colores, esBarra: false)]);
    }

    /// <summary>
    /// Dos o más magnitudes por período en el mismo eje de pesos (MM-27: lo facturado, las compras facturadas y los
    /// remitos). La primera serie va en carmín y las demás en el gris de contexto (la tercera, más clara), igual que en el
    /// documento exportado. Con <paramref name="comoBarras"/> se agrupan barras: sirven para comparar períodos sueltos.
    /// Sin él se dibujan líneas: sirven cuando cada punto incluye a los anteriores (acumulado, ventana móvil) o cuando hay
    /// muchos puntos (días). La referencia opcional (el tope de la categoría) va en una línea de puntos.
    /// </summary>
    public static GraficoPantalla ComparacionPorPeriodo(
        IReadOnlyList<string> etiquetas,
        IReadOnlyList<SerieComparada> series,
        bool comoBarras,
        decimal? referencia = null,
        string nombreReferencia = "",
        bool ultimoPuntoParcial = false,
        int maximoEtiquetas = 12)
    {
        ArgumentNullException.ThrowIfNull(etiquetas);
        ArgumentNullException.ThrowIfNull(series);

        if (series.Count == 0 || series.All(s => s.Valores.Count == 0))
        {
            return GraficoPantalla.Vacio;
        }

        var colores = LeerColores();
        var dibujadas = new List<ISeries>();
        var escala = new List<double>();

        for (var i = 0; i < series.Count; i++)
        {
            var datos = series[i].Valores.Select(v => (double)v).ToArray();
            var color = ColorDeSerie(i, colores);
            escala.AddRange(datos);

            if (comoBarras)
            {
                dibujadas.Add(new ColumnSeries<double>
                {
                    Name = series[i].Nombre,
                    Values = datos,
                    Fill = new SolidColorPaint(color),
                    Rx = 3,
                    Ry = 3,
                    MaxBarWidth = 18,
                    YToolTipLabelFormatter = punto => FormatoReporte.MonedaSinCentavos((decimal)punto.Model)
                });
                continue;
            }

            // Mismo criterio que Lineas: el período en curso se dibuja punteado para no leerse como una caída.
            var hayTramoParcial = ultimoPuntoParcial && datos.Length >= 2;
            dibujadas.Add(new LineSeries<double>
            {
                Name = series[i].Nombre,
                Values = hayTramoParcial ? datos[..^1] : datos,
                Stroke = new SolidColorPaint(color, 2),
                GeometrySize = 6,
                GeometryStroke = new SolidColorPaint(color, 2),
                GeometryFill = new SolidColorPaint(color),
                LineSmoothness = 0,
                Fill = null,
                ZIndex = 1,
                YToolTipLabelFormatter = punto => FormatoReporte.MonedaSinCentavos((decimal)punto.Model)
            });

            if (hayTramoParcial)
            {
                dibujadas.Add(CrearTramoParcial(series[i].Nombre, datos, color, colores.Fondo));
            }
        }

        var cantidad = series.Max(s => s.Valores.Count);
        if (referencia is > 0)
        {
            var linea = (double)referencia.Value;
            dibujadas.Add(CrearLineaDeReferencia(nombreReferencia, linea, cantidad, colores));
            escala.Add(linea);
        }

        return new GraficoPantalla(
            dibujadas.ToArray(),
            [CrearEjePeriodos(etiquetas, maximoEtiquetas, colores)],
            [CrearEjeValores(escala.ToArray(), colores, esBarra: false)]);
    }

    /// <summary>
    /// Una relación en porcentaje por período (MM-27: compras sobre facturado) con la línea de puntos del umbral. Un
    /// período sin facturación no tiene relación: queda como un hueco en la línea, no como un cero, porque un cero diría
    /// "no compraste nada" y significa lo contrario. Se dibuja aparte de los importes: pesos y porcentajes en el mismo
    /// gráfico obligarían a un doble eje con escalas arbitrarias.
    /// </summary>
    public static GraficoPantalla RelacionConUmbral(
        string nombreSerie,
        IReadOnlyList<string> etiquetas,
        IReadOnlyList<decimal?> valores,
        decimal umbral,
        string nombreUmbral,
        bool ultimoPuntoParcial = false,
        int maximoEtiquetas = 12)
    {
        ArgumentNullException.ThrowIfNull(etiquetas);
        ArgumentNullException.ThrowIfNull(valores);

        if (valores.Count == 0)
        {
            return GraficoPantalla.Vacio;
        }

        var colores = LeerColores();
        var puntos = valores
            .Select((valor, indice) => new ObservablePoint(indice, valor is decimal v ? (double)v : null))
            .ToArray();

        var hayTramoParcial = ultimoPuntoParcial && valores.Count >= 2 && valores[^1] is not null && valores[^2] is not null;
        var dibujadas = new List<ISeries>
        {
            new LineSeries<ObservablePoint>
            {
                Name = nombreSerie,
                Values = hayTramoParcial ? puntos[..^1] : puntos,
                Stroke = new SolidColorPaint(colores.Marca, 2),
                GeometrySize = 6,
                GeometryStroke = new SolidColorPaint(colores.Marca, 2),
                GeometryFill = new SolidColorPaint(colores.Marca),
                LineSmoothness = 0,
                Fill = null,
                ZIndex = 1,
                YToolTipLabelFormatter = punto => punto.Model?.Y is double y
                    ? FormatoReporte.Porcentaje((decimal)y)
                    : "Sin facturación"
            }
        };

        if (hayTramoParcial)
        {
            var datos = valores.Select(v => (double)(v ?? 0m)).ToArray();
            dibujadas.Add(CrearTramoParcial(nombreSerie, datos, colores.Marca, colores.Fondo));
        }

        var linea = (double)umbral;
        dibujadas.Add(CrearLineaDeReferencia(nombreUmbral, linea, valores.Count, colores, porcentaje: true));

        var maximo = valores.Where(v => v is not null).Select(v => (double)v!.Value).Append(linea).Max();
        var ejePorcentaje = new Axis
        {
            LabelsPaint = new SolidColorPaint(colores.Texto),
            TextSize = TamanoTexto,
            SeparatorsPaint = new SolidColorPaint(colores.Grilla, 1),
            Labeler = valor => valor.ToString("N0", FormatoReporte.Cultura) + " %",
            MinLimit = 0,
            MinStep = PasoRedondo(maximo / SeparadoresEnLineas, soloEnteros: true),
            ForceStepToMin = true
        };

        return new GraficoPantalla(dibujadas.ToArray(), [CrearEjePeriodos(etiquetas, maximoEtiquetas, colores)], [ejePorcentaje]);
    }

    /// <summary>Carmín para la primera serie, gris para la segunda y gris más claro para las siguientes.</summary>
    private static SKColor ColorDeSerie(int indice, ColoresGrafico colores)
    {
        return indice switch
        {
            0 => colores.Marca,
            1 => colores.Texto,
            _ => colores.Texto.WithAlpha(0x80)
        };
    }

    /// <summary>Línea horizontal de puntos, sin marcadores, que no compite con los datos.</summary>
    private static LineSeries<double> CrearLineaDeReferencia(
        string nombre,
        double valor,
        int cantidad,
        ColoresGrafico colores,
        bool porcentaje = false)
    {
        return new LineSeries<double>
        {
            Name = nombre,
            Values = Enumerable.Repeat(valor, Math.Max(cantidad, 1)).ToArray(),
            Stroke = new SolidColorPaint(colores.Texto, 2) { PathEffect = new DashEffect([2f, 4f]) },
            GeometrySize = 0,
            GeometryStroke = null,
            GeometryFill = null,
            LineSmoothness = 0,
            Fill = null,
            ZIndex = 2,
            YToolTipLabelFormatter = punto => porcentaje
                ? FormatoReporte.Porcentaje((decimal)punto.Model)
                : FormatoReporte.MonedaSinCentavos((decimal)punto.Model)
        };
    }

    /// <summary>Eje de categorías de los períodos, con a lo sumo <paramref name="maximoEtiquetas"/> etiquetas visibles.</summary>
    private static Axis CrearEjePeriodos(IReadOnlyList<string> etiquetas, int maximoEtiquetas, ColoresGrafico colores)
    {
        return new Axis
        {
            Labels = EtiquetasEspaciadas(etiquetas, maximoEtiquetas),
            LabelsPaint = new SolidColorPaint(colores.Texto),
            TextSize = TamanoTexto,
            LabelsRotation = 0,
            MinStep = 1,
            ForceStepToMin = true
        };
    }

    /// <summary>Deja una etiqueta de cada <see cref="PasoEtiquetas"/> y vacía las demás, sin cambiar la cantidad de puntos.</summary>
    public static string[] EtiquetasEspaciadas(IReadOnlyList<string> etiquetas, int maximoEtiquetas = MaximoEtiquetasLinea)
    {
        ArgumentNullException.ThrowIfNull(etiquetas);

        var paso = PasoEtiquetas(etiquetas.Count, maximoEtiquetas);
        return etiquetas.Select((etiqueta, indice) => indice % paso == 0 ? etiqueta : string.Empty).ToArray();
    }

    /// <summary>Paso entre etiquetas del eje de categorías de una línea: ceil(n / máximo), nunca menos de 1.</summary>
    public static int PasoEtiquetas(int cantidad, int maximoEtiquetas = MaximoEtiquetasLinea)
    {
        return Math.Max(1, (int)Math.Ceiling(cantidad / (double)maximoEtiquetas));
    }

    /// <summary>
    /// Corta por el medio una etiqueta larga conservando el final: en una librería los artículos de una misma línea
    /// difieren al final del nombre ("…tomo 2" / "…tomo 16").
    /// </summary>
    public static string Truncar(string etiqueta, int largoMaximo = LargoMaximoEtiqueta)
    {
        ArgumentNullException.ThrowIfNull(etiqueta);

        if (etiqueta.Length <= largoMaximo)
        {
            return etiqueta;
        }

        // Dos quintos del lugar para el final del nombre, el resto para el principio y un carácter para el "…".
        var caracteresFinales = (largoMaximo - 1) * 2 / 5;
        var caracteresIniciales = largoMaximo - 1 - caracteresFinales;
        var inicio = etiqueta[..caracteresIniciales].TrimEnd();
        var fin = etiqueta[^caracteresFinales..].TrimStart();

        return $"{inicio}…{fin}";
    }

    /// <summary>
    /// Eje de valores. Arranca en cero si no hay negativos (en una barra la longitud es el dato, D-22); con negativos el
    /// mínimo baja un 10 % para que el cero quede dentro del rango, y si todo es negativo el máximo se fija en cero. El
    /// paso entre separadores es "redondo" y deja unos cinco, para que las etiquetas no se pisen.
    /// </summary>
    private static Axis CrearEjeValores(double[] datos, ColoresGrafico colores, bool esBarra)
    {
        var minimo = datos.Length == 0 ? 0 : datos.Min();
        var maximo = datos.Length == 0 ? 0 : datos.Max();
        var maximoAbsoluto = datos.Select(Math.Abs).DefaultIfEmpty(0).Max();

        // Los decimales solo se justifican si algún dato los tiene: un eje de unidades no puede mostrar "2,00".
        var soloEnteros = datos.All(v => v == Math.Floor(v));

        var eje = new Axis
        {
            LabelsPaint = new SolidColorPaint(colores.Texto),
            TextSize = TamanoTexto,
            SeparatorsPaint = new SolidColorPaint(colores.Grilla, 1),
            Labeler = valor => FormatoReporte.EtiquetaEje(valor, maximoAbsoluto, soloEnteros)
        };

        var limiteInferior = minimo;
        var limiteSuperior = maximo;

        if (minimo >= 0 || esBarra)
        {
            limiteInferior = minimo < 0 ? minimo * 1.1 : 0;
            eje.MinLimit = limiteInferior;
        }

        if (esBarra && maximo <= 0)
        {
            limiteSuperior = 0;
            eje.MaxLimit = 0;
        }
        else if (esBarra)
        {
            // Lugar a la derecha de la barra más larga para su etiqueta de valor.
            limiteSuperior = maximo * (1 + MargenEtiquetaBarra);
            eje.MaxLimit = limiteSuperior;
        }

        var rango = limiteSuperior - limiteInferior;
        if (rango > 0)
        {
            eje.MinStep = PasoRedondo(rango / (esBarra ? SeparadoresEnBarras : SeparadoresEnLineas), soloEnteros);
            eje.ForceStepToMin = true;
        }

        return eje;
    }

    /// <summary>
    /// Menor paso "redondo" (1, 2, 2,5 o 5 por una potencia de diez) que sea al menos <paramref name="pasoCrudo"/>. Con
    /// datos enteros nunca baja de 1, para que no haya dos separadores con la misma etiqueta.
    /// </summary>
    public static double PasoRedondo(double pasoCrudo, bool soloEnteros)
    {
        if (pasoCrudo <= 0 || double.IsNaN(pasoCrudo) || double.IsInfinity(pasoCrudo))
        {
            return 1;
        }

        var potencia = Math.Pow(10, Math.Floor(Math.Log10(pasoCrudo)));
        var paso = s_multiplos
            .Select(multiplo => multiplo * potencia)
            .First(candidato => candidato >= pasoCrudo * (1 - 1e-9));

        return soloEnteros ? Math.Max(paso, 1) : paso;
    }

    private static ColoresGrafico LeerColores()
    {
        return new ColoresGrafico(
            LeerRecurso("PrimaryBrush", s_marcaPorDefecto),
            LeerRecurso("SurfaceBorderBrush", s_grillaPorDefecto),
            LeerRecurso("TextSecondaryBrush", s_textoPorDefecto),
            LeerRecurso("SurfaceCardBrush", s_fondoPorDefecto));
    }

    /// <summary>
    /// Lee el color de un token del sistema de diseño (Styles/Colors.xaml) para que el gráfico siga la paleta. Sin
    /// recursos de aplicación, o desde un hilo que no es el de UI, devuelve el respaldo.
    /// </summary>
    private static SKColor LeerRecurso(string clave, SKColor respaldo)
    {
        try
        {
            if (System.Windows.Application.Current?.TryFindResource(clave) is SolidColorBrush pincel)
            {
                var color = pincel.Color;
                return new SKColor(color.R, color.G, color.B, color.A);
            }
        }
        catch (InvalidOperationException)
        {
            // Acceso desde un hilo ajeno al Dispatcher de la aplicación.
        }

        return respaldo;
    }

    private readonly record struct ColoresGrafico(SKColor Marca, SKColor Grilla, SKColor Texto, SKColor Fondo);
}
