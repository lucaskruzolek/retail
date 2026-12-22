using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FluentAssertions;
using QuestPDF.Fluent;
using Retail.Application.DTOs.Fiscal;
using Retail.Domain.Common;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;
using Retail.Infrastructure.Facturas;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Facturas;

/// <summary>
/// Factura en PDF (VF-16, VF-17, RF-33). QuestPDF comprime las páginas, así que el contenido se verifica sobre el modelo
/// intermedio <see cref="ContenidoFacturaPdf"/> (todo lo que se imprime) y el exportador real se prueba para confirmar
/// que escribe un PDF válido en la ruta pedida.
/// </summary>
public class ExportadorFacturaPdfTests
{
    private const string VariableDeMuestra = "RETAIL_FACTURA_MUESTRA";

    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

    [Theory]
    [InlineData(TipoComprobanteFiscalEnum.FacturaA)]
    [InlineData(TipoComprobanteFiscalEnum.FacturaB)]
    [InlineData(TipoComprobanteFiscalEnum.FacturaC)]
    public async Task ExportarAsync_FacturaAutorizada_EscribePdfEnLaRuta(TipoComprobanteFiscalEnum tipo)
    {
        // Arrange
        var exportador = new ExportadorFacturaPdf();
        var ruta = Path.Combine(Path.GetTempPath(), $"factura-{Guid.NewGuid():N}.pdf");

        try
        {
            // Act
            await exportador.ExportarAsync(CrearFactura(tipo), ruta);

            // Assert
            var bytes = await File.ReadAllBytesAsync(ruta);
            bytes.Length.Should().BeGreaterThan(1000);
            Encoding.ASCII.GetString(bytes, 0, 4).Should().Be("%PDF");
        }
        finally
        {
            File.Delete(ruta);
        }
    }

    [Fact]
    public async Task ExportarAsync_RutaVacia_LanzaArgumentException()
    {
        // Arrange
        var exportador = new ExportadorFacturaPdf();

        // Act
        var act = () => exportador.ExportarAsync(CrearFactura(TipoComprobanteFiscalEnum.FacturaB), " ");

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task ExportarAsync_ComprobanteSinCae_LanzaArgumentException()
    {
        // Arrange: sin CAE no hay factura que imprimir
        var factura = CrearFactura(TipoComprobanteFiscalEnum.FacturaB);
        factura = factura with
        {
            Comprobante = factura.Comprobante with { Estado = EstadoComprobanteFiscalEnum.Incierto, Cae = null },
            DatosQr = factura.DatosQr with
            {
                Comprobante = factura.Comprobante with { Estado = EstadoComprobanteFiscalEnum.Incierto, Cae = null }
            }
        };
        var exportador = new ExportadorFacturaPdf();

        // Act
        var act = () => exportador.ExportarAsync(factura, Path.Combine(Path.GetTempPath(), "no-se-crea.pdf"));

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Theory]
    [InlineData(TipoComprobanteFiscalEnum.FacturaA, "A", "CÓD. 01")]
    [InlineData(TipoComprobanteFiscalEnum.FacturaB, "B", "CÓD. 06")]
    [InlineData(TipoComprobanteFiscalEnum.FacturaC, "C", "CÓD. 11")]
    public void Crear_CadaTipo_ImprimeLetraYCodigoDeArca(TipoComprobanteFiscalEnum tipo, string letra, string codigo)
    {
        // Act
        var contenido = ContenidoFacturaPdf.Crear(CrearFactura(tipo));

        // Assert
        contenido.Letra.Should().Be(letra);
        contenido.CodigoComprobante.Should().Be(codigo);
        contenido.TodosLosTextos().Should().Contain("ORIGINAL");
    }

    [Fact]
    public void Crear_FacturaB_ContieneEncabezadoReceptorYPie()
    {
        // Act
        var contenido = ContenidoFacturaPdf.Crear(CrearFactura(TipoComprobanteFiscalEnum.FacturaB));

        // Assert
        var textos = contenido.TodosLosTextos().ToList();
        contenido.RazonSocial.Should().Be("Librería Retail S.R.L.");
        contenido.DomicilioComercial.Should().Be("Av. Siempreviva 742, Rosario");
        contenido.CondicionIvaEmisor.Should().Be("Responsable Inscripto");
        contenido.Titulo.Should().Be("FACTURA");
        contenido.Numero.Should().Be("00003-00000127");
        contenido.FechaEmision.Should().Be("28/11/2026");
        contenido.Cuit.Should().Be("30-11223344-9");
        contenido.IngresosBrutos.Should().Be("901-123456-7");
        contenido.InicioActividades.Should().Be("01/03/2015");
        contenido.ReceptorNombre.Should().Be("Consumidor Final");
        contenido.ReceptorDocumento.Should().Be("DNI 30111222");
        contenido.ReceptorCondicionIva.Should().Be("Consumidor Final");
        contenido.CondicionVenta.Should().Be("Contado");
        contenido.Cae.Should().Be("74123456789012");
        contenido.VencimientoCae.Should().Be("08/12/2026");
        textos.Should().Contain("Comprobante autorizado");
        contenido.ImagenQr.Take(4).Should().Equal(0x89, 0x50, 0x4E, 0x47);
    }

    [Fact]
    public void Crear_ReceptorConDomicilioYCuentaCorriente_LosImprime()
    {
        // Arrange
        var factura = CrearFactura(TipoComprobanteFiscalEnum.FacturaA) with
        {
            Receptor = new ReceptorFacturaDto
            {
                Nombre = "Papelera del Sur S.A.",
                DomicilioFiscal = "Mitre 1234, Rosario",
                TipoDocumento = TipoDocumentoEnum.Cuit,
                NumeroDocumento = "30711111114",
                CondicionIva = CondicionIvaEnum.ResponsableInscripto
            },
            CondicionVenta = CondicionVentaFacturaEnum.CuentaCorriente
        };

        // Act
        var contenido = ContenidoFacturaPdf.Crear(factura);

        // Assert
        contenido.ReceptorDocumento.Should().Be("CUIT 30-71111111-4");
        contenido.ReceptorCondicionIva.Should().Be("Responsable Inscripto");
        contenido.ReceptorDomicilio.Should().Be("Mitre 1234, Rosario");
        contenido.CondicionVenta.Should().Be("Cuenta corriente");
    }

    [Fact]
    public void Crear_ReceptorAnonimo_ImprimeDocumentoSinIdentificar()
    {
        // Arrange
        var factura = CrearFactura(TipoComprobanteFiscalEnum.FacturaB) with
        {
            Receptor = new ReceptorFacturaDto { Nombre = "Consumidor Final", CondicionIva = CondicionIvaEnum.ConsumidorFinal }
        };

        // Act
        var contenido = ContenidoFacturaPdf.Crear(factura);

        // Assert
        contenido.ReceptorDocumento.Should().Be("Sin identificar");
    }

    [Fact]
    public void Crear_FacturaA_DiscriminaIvaConPreciosSinIva()
    {
        // Act
        var contenido = ContenidoFacturaPdf.Crear(CrearFactura(TipoComprobanteFiscalEnum.FacturaA));

        // Assert
        contenido.DiscriminaIva.Should().BeTrue();
        var gravado = contenido.Renglones[0];
        gravado.PrecioUnitario.Should().Be(1000m.ToString("C2", Cultura));
        gravado.Importe.Should().Be(2000m.ToString("C2", Cultura));
        gravado.Alicuota.Should().Be("21%");
        contenido.Renglones[2].Alicuota.Should().Be("Exento");

        var etiquetas = contenido.Totales.Select(t => t.Etiqueta).ToList();
        etiquetas.Should().Equal("Importe neto gravado", "IVA 21%", "IVA 10,5%", "Importe exento", "TOTAL");
        contenido.Totales.Single(t => t.Etiqueta == "Importe neto gravado").Importe.Should().Be(2400m.ToString("C2", Cultura));
        contenido.Totales.Single(t => t.Etiqueta == "IVA 21%").Importe.Should().Be(420m.ToString("C2", Cultura));
        contenido.Totales.Single(t => t.Etiqueta == "IVA 10,5%").Importe.Should().Be(42m.ToString("C2", Cultura));
        contenido.Totales.Single(t => t.EsTotal).Importe.Should().Be(3362m.ToString("C2", Cultura));
        contenido.LeyendaIvaContenido.Should().BeNull();
    }

    [Fact]
    public void Crear_FacturaASinImporteExento_NoImprimeLaFilaExento()
    {
        // Arrange
        var factura = CrearFactura(TipoComprobanteFiscalEnum.FacturaA) with { ImporteExento = 0m };

        // Act
        var contenido = ContenidoFacturaPdf.Crear(factura);

        // Assert
        contenido.Totales.Select(t => t.Etiqueta).Should().NotContain("Importe exento");
    }

    [Fact]
    public void Crear_FacturaB_ImprimePreciosConIvaYLaLeyendaDeIvaContenido()
    {
        // Act
        var contenido = ContenidoFacturaPdf.Crear(CrearFactura(TipoComprobanteFiscalEnum.FacturaB));

        // Assert
        contenido.DiscriminaIva.Should().BeFalse();
        var renglon = contenido.Renglones[0];
        renglon.PrecioUnitario.Should().Be(1210m.ToString("C2", Cultura));
        renglon.Importe.Should().Be(2420m.ToString("C2", Cultura));
        renglon.Alicuota.Should().BeNull();
        contenido.Totales.Select(t => t.Etiqueta).Should().Equal("TOTAL");
        contenido.LeyendaIvaContenido.Should().Be(
            "Régimen de Transparencia Fiscal al Consumidor (Ley 27.743): IVA contenido " + 462m.ToString("C2", Cultura));
    }

    [Fact]
    public void Crear_FacturaC_SoloImprimeElTotalYNoDiscriminaIva()
    {
        // Act
        var contenido = ContenidoFacturaPdf.Crear(CrearFactura(TipoComprobanteFiscalEnum.FacturaC));

        // Assert
        contenido.DiscriminaIva.Should().BeFalse();
        contenido.Totales.Select(t => t.Etiqueta).Should().Equal("TOTAL");
        contenido.LeyendaIvaContenido.Should().BeNull();
        contenido.TodosLosTextos().Should().NotContain(t => t.Contains("IVA contenido") || t.Contains("neto gravado"));
    }

    [Fact]
    public void Crear_FacturaAConDescuento_ElBloqueSinIvaCierraConElTotal()
    {
        // Arrange
        var factura = ConDescuento(CrearFactura(TipoComprobanteFiscalEnum.FacturaA), 362m);
        decimal subtotalNeto = factura.Renglones.Sum(r => r.ImporteSinIva);
        decimal descuentoNeto = subtotalNeto - (factura.ImporteNetoGravado + factura.ImporteExento);

        // Act
        var contenido = ContenidoFacturaPdf.Crear(factura);

        // Assert: en la A el subtotal y el descuento van sin IVA, y Subtotal - Descuento + IVA = Total.
        (subtotalNeto - descuentoNeto + factura.ImporteIva).Should().Be(factura.Total);
        contenido.Totales.Should().Contain(t => t.Etiqueta == "Subtotal" && t.Importe == subtotalNeto.ToString("C2", new CultureInfo("es-AR")));
        contenido.Totales.Should().Contain(t => t.Etiqueta == "Descuento" && t.Importe == "-" + descuentoNeto.ToString("C2", new CultureInfo("es-AR")));
        contenido.Totales.Should().NotContain(t => t.Etiqueta.Contains("IVA incluido", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(TipoComprobanteFiscalEnum.FacturaA)]
    [InlineData(TipoComprobanteFiscalEnum.FacturaB)]
    [InlineData(TipoComprobanteFiscalEnum.FacturaC)]
    public void Crear_ConDescuento_ImprimeSubtotalYDescuento(TipoComprobanteFiscalEnum tipo)
    {
        // Arrange
        var factura = ConDescuento(CrearFactura(tipo), 362m);

        // Act
        var contenido = ContenidoFacturaPdf.Crear(factura);

        // Assert
        var etiquetas = contenido.Totales.Select(t => t.Etiqueta).ToList();
        etiquetas.Should().Contain(e => e.StartsWith("Subtotal", StringComparison.Ordinal));
        etiquetas.Should().Contain("Descuento");
        // En B y C el descuento se informa con IVA, como los precios; en la A va sin IVA (ver el test de cierre de la A).
        if (tipo != TipoComprobanteFiscalEnum.FacturaA)
        {
            contenido.Totales.Single(t => t.Etiqueta == "Descuento").Importe.Should().Be("-" + 362m.ToString("C2", Cultura));
        }

        contenido.Totales.Single(t => t.EsTotal).Importe.Should().Be(3000m.ToString("C2", Cultura));
    }

    [Fact]
    public void Crear_SinDescuento_NoImprimeSubtotalNiDescuento()
    {
        // Act
        var contenido = ContenidoFacturaPdf.Crear(CrearFactura(TipoComprobanteFiscalEnum.FacturaB));

        // Assert
        contenido.Totales.Select(t => t.Etiqueta).Should().NotContain("Descuento");
    }

    [Theory]
    [InlineData(TipoComprobanteFiscalEnum.FacturaA)]
    [InlineData(TipoComprobanteFiscalEnum.FacturaB)]
    [InlineData(TipoComprobanteFiscalEnum.FacturaC)]
    public void Crear_CualquierTipo_NoImprimeMarcasDeTerceros(TipoComprobanteFiscalEnum tipo)
    {
        // Act
        var contenido = ContenidoFacturaPdf.Crear(CrearFactura(tipo));

        // Assert: VF-18, la factura no lleva el logo de ARCA ni otra marca; solo el QR y los datos del comprobante
        contenido.TodosLosTextos().Should().NotContain(t => Regex.IsMatch(t, @"\bARCA\b", RegexOptions.IgnoreCase)
            || Regex.IsMatch(t, @"\bAFIP\b", RegexOptions.IgnoreCase));
    }

    [Theory]
    [InlineData(TipoComprobanteFiscalEnum.FacturaA)]
    [InlineData(TipoComprobanteFiscalEnum.FacturaB)]
    [InlineData(TipoComprobanteFiscalEnum.FacturaC)]
    public void CrearDocumento_ConContenido_ComponeSinErrores(TipoComprobanteFiscalEnum tipo)
    {
        // Arrange
        var contenido = ContenidoFacturaPdf.Crear(ConDescuento(CrearFactura(tipo), 362m));

        // Act
        using var flujo = new MemoryStream();
        var act = () => ExportadorFacturaPdf.CrearDocumento(contenido).GeneratePdf(flujo);

        // Assert
        act.Should().NotThrow();
        flujo.Length.Should().BeGreaterThan(0);
    }

    /// <summary>
    /// Genera PDF y PNG de muestra de cada tipo para revisarlos a ojo. Solo corre si la variable de entorno
    /// <c>RETAIL_FACTURA_MUESTRA</c> apunta a una carpeta.
    /// </summary>
    [Fact]
    [Trait("Category", "Snapshot")]
    public async Task ExportarAsync_ConVariableDeMuestra_EscribePdfYPngDeCadaTipo()
    {
        // Arrange
        var carpeta = Environment.GetEnvironmentVariable(VariableDeMuestra);
        if (string.IsNullOrWhiteSpace(carpeta))
        {
            return;
        }

        Directory.CreateDirectory(carpeta);
        var exportador = new ExportadorFacturaPdf();

        foreach (var tipo in new[] { TipoComprobanteFiscalEnum.FacturaA, TipoComprobanteFiscalEnum.FacturaB, TipoComprobanteFiscalEnum.FacturaC })
        {
            // Act
            var factura = ConDescuento(CrearFactura(tipo), 362m);
            var nombre = $"factura-{tipo.ToString().Last()}";
            await exportador.ExportarAsync(factura, Path.Combine(carpeta, nombre + ".pdf"));
            var primeraPagina = ExportadorFacturaPdf.CrearDocumento(ContenidoFacturaPdf.Crear(factura)).GenerateImages().First();
            await File.WriteAllBytesAsync(Path.Combine(carpeta, nombre + ".png"), primeraPagina);

            // Assert
            File.Exists(Path.Combine(carpeta, nombre + ".pdf")).Should().BeTrue();
        }
    }

    /// <summary>
    /// Aplica un descuento a la factura de muestra y recalcula el desglose con <see cref="DesgloseIva"/>, igual que
    /// Aplicación: así los totales de la muestra cierran como los de una factura real.
    /// </summary>
    private static FacturaPdfDto ConDescuento(FacturaPdfDto factura, decimal descuento)
    {
        var tipo = factura.Comprobante.TipoComprobante;
        var desglose = DesgloseIva.Calcular(
            factura.Renglones.Select(r => new RenglonGravable(r.TratamientoIva, r.Importe)).ToList(),
            descuento,
            tipo);

        return factura with
        {
            Subtotal = factura.Renglones.Sum(r => r.Importe),
            Descuento = descuento,
            Total = desglose.ImporteTotal,
            ImporteNetoGravado = desglose.ImporteNetoGravado,
            ImporteExento = desglose.ImporteExento,
            ImporteIva = desglose.ImporteIva,
            Alicuotas = desglose.Alicuotas
                .Select(a => new AlicuotaFacturaDto
                {
                    AlicuotaPorcentaje = ReglasComprobanteFiscal.PorcentajeIva(a.Tratamiento) * 100m,
                    ImporteNetoGravado = a.BaseImponible,
                    ImporteIva = a.Importe
                })
                .ToList()
        };
    }

    [Theory]
    [InlineData(TipoComprobanteFiscalEnum.FacturaA, 100)]
    [InlineData(TipoComprobanteFiscalEnum.FacturaB, 121)]
    public void Crear_RenglonConBonificacion_LaInformaSinIvaSoloEnLaFacturaA(TipoComprobanteFiscalEnum tipo, decimal esperada)
    {
        var factura = CrearFactura(tipo);
        var renglones = factura.Renglones.ToList();
        renglones[0] = renglones[0] with { Bonificacion = 121m, BonificacionSinIva = 100m };

        var contenido = ContenidoFacturaPdf.Crear(factura with { Renglones = renglones });

        contenido.Renglones[0].Bonificacion.Should().Contain(esperada.ToString("N2", CultureInfo.GetCultureInfo("es-AR")));
        contenido.Renglones[1].Bonificacion.Should().BeNull();
    }

    private static FacturaPdfDto CrearFactura(TipoComprobanteFiscalEnum tipo)
    {
        var esA = tipo == TipoComprobanteFiscalEnum.FacturaA;
        var esB = tipo == TipoComprobanteFiscalEnum.FacturaB;

        var comprobante = new ComprobanteFiscalDto
        {
            IdComprobante = 1,
            IdVenta = 1,
            TipoComprobante = tipo,
            PuntoVenta = 3,
            NumeroComprobante = 127,
            Estado = EstadoComprobanteFiscalEnum.Autorizado,
            Cae = "74123456789012",
            FechaVtoCae = new DateOnly(2026, 12, 8),
            FechaComprobante = new DateOnly(2026, 11, 28),
            ImporteTotal = 3362m,
            CantidadIntentos = 1
        };

        return new FacturaPdfDto
        {
            Emisor = new EmisorFacturaDto
            {
                RazonSocial = "Librería Retail S.R.L.",
                DomicilioComercial = "Av. Siempreviva 742, Rosario",
                Cuit = "30112233449",
                CondicionFiscal = tipo == TipoComprobanteFiscalEnum.FacturaC
                    ? CondicionFiscalEmisorEnum.Monotributo
                    : CondicionFiscalEmisorEnum.ResponsableInscripto,
                IngresosBrutos = "901-123456-7",
                InicioActividades = new DateOnly(2015, 3, 1)
            },
            Comprobante = comprobante,
            Receptor = esA
                ? new ReceptorFacturaDto
                {
                    Nombre = "Papelera del Sur S.A.",
                    TipoDocumento = TipoDocumentoEnum.Cuit,
                    NumeroDocumento = "30711111114",
                    CondicionIva = CondicionIvaEnum.ResponsableInscripto
                }
                : new ReceptorFacturaDto
                {
                    Nombre = "Consumidor Final",
                    TipoDocumento = TipoDocumentoEnum.Dni,
                    NumeroDocumento = "30111222",
                    CondicionIva = CondicionIvaEnum.ConsumidorFinal
                },
            CondicionVenta = CondicionVentaFacturaEnum.Contado,
            Renglones =
            [
                new RenglonFacturaDto
                {
                    Descripcion = "Caja Marcadores al Agua x12",
                    Cantidad = 2,
                    PrecioUnitario = 1210m,
                    TratamientoIva = TratamientoIvaEnum.Gravado21,
                    AlicuotaPorcentaje = 21m,
                    Importe = 2420m,
                    PrecioUnitarioSinIva = 1000m,
                    ImporteSinIva = 2000m
                },
                new RenglonFacturaDto
                {
                    Descripcion = "Cuaderno A4 tapa dura",
                    Cantidad = 1,
                    PrecioUnitario = 442m,
                    TratamientoIva = TratamientoIvaEnum.Gravado10_5,
                    AlicuotaPorcentaje = 10.5m,
                    Importe = 442m,
                    PrecioUnitarioSinIva = 400m,
                    ImporteSinIva = 400m
                },
                new RenglonFacturaDto
                {
                    Descripcion = "Novela (libro exento)",
                    Cantidad = 1,
                    PrecioUnitario = 500m,
                    TratamientoIva = TratamientoIvaEnum.Exento,
                    AlicuotaPorcentaje = 0m,
                    Importe = 500m,
                    PrecioUnitarioSinIva = 500m,
                    ImporteSinIva = 500m
                }
            ],
            Subtotal = 3362m,
            Descuento = 0m,
            Total = 3362m,
            ImporteNetoGravado = esA || esB ? 2400m : 3362m,
            ImporteExento = 500m,
            ImporteIva = 462m,
            Alicuotas = esA
                ? [
                    new AlicuotaFacturaDto { AlicuotaPorcentaje = 10.5m, ImporteNetoGravado = 400m, ImporteIva = 42m },
                    new AlicuotaFacturaDto { AlicuotaPorcentaje = 21m, ImporteNetoGravado = 2000m, ImporteIva = 420m }
                ]
                : [],
            DatosQr = new DatosFiscalesTicketDto
            {
                Comprobante = comprobante,
                CuitEmisor = "30112233449",
                CondicionFiscalEmisor = CondicionFiscalEmisorEnum.ResponsableInscripto,
                ReceptorTipoDocumento = esA ? TipoDocumentoEnum.Cuit : TipoDocumentoEnum.Dni,
                ReceptorNumeroDocumento = esA ? "30711111114" : "30111222",
                ReceptorCondicionIva = esA ? CondicionIvaEnum.ResponsableInscripto : CondicionIvaEnum.ConsumidorFinal,
                IvaContenido = esB ? 462m : 0m
            }
        };
    }
}
