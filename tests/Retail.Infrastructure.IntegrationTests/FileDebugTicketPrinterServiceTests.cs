using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Retail.Application.DTOs.Common;
using Retail.Application.DTOs.Caja;
using Retail.Application.DTOs.Clientes;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.DTOs.Liquidaciones;
using Retail.Application.DTOs.Listas;
using Retail.Application.DTOs.Presupuestos;
using Retail.Application.DTOs.Ventas;
using Retail.Domain.Enums;
using Retail.Infrastructure.Hardware;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests;

public class FileDebugTicketPrinterServiceTests : IDisposable
{
    private readonly string _testDirectory;
    private readonly FileDebugTicketPrinterService _sut;

    public FileDebugTicketPrinterServiceTests()
    {
        _testDirectory = Path.Combine(Path.GetTempPath(), "retail_test_tickets_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testDirectory);

        var options = Options.Create(new TicketPrinterOptions
        {
            OutputDirectory = _testDirectory,
            PrintToConsole = false,
            AnchoCaracteres = 42,
            NombreComercio = "LIBRERÍA RETAIL TEST",
            Direccion = "Calle Falsa 123"
        });

        var logger = Substitute.For<ILogger<FileDebugTicketPrinterService>>();
        _sut = new FileDebugTicketPrinterService(options, logger);
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDirectory))
        {
            try
            {
                Directory.Delete(_testDirectory, true);
            }
            catch
            {
                // Ignorar excepciones de limpieza en carpetas temporales
            }
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task ImprimirLiquidacionAsync_SinFactura_DetallaVentasCobroYAclaraQueNoEsFactura()
    {
        // Arrange: la venta 11 ya tenía su factura, así que se cobra aparte
        var liquidacion = new LiquidacionDto
        {
            IdLiquidacion = 15,
            IdCliente = 5,
            ClienteNombre = "Escuela N.º 12",
            FechaHora = new DateTime(2026, 12, 29, 15, 0, 0, DateTimeKind.Utc),
            IdTurno = 1,
            IdUsuario = 3,
            ModoPrecio = ModoPrecioLiquidacionEnum.Actualizado,
            Ventas =
            [
                new() { IdVenta = 10, SoloCobro = false, ImporteLiquidado = 2500m },
                new() { IdVenta = 11, SoloCobro = true, ImporteLiquidado = 700m }
            ],
            Renglones =
            [
                new()
                {
                    Descripcion = "Cuaderno Espiral A4",
                    Cantidad = 2,
                    Precio = 1300m,
                    Bonificacion = 100m,
                    Importe = 2500m,
                    TratamientoIva = TratamientoIvaEnum.Gravado21
                }
            ],
            TotalOriginal = 2700m,
            Total = 3200m,
            TotalFacturable = 2500m,
            ACuentaAplicado = 200m,
            Cobrado = 3000m,
            MedioPago = MedioPagoEnum.Efectivo
        };

        // Act
        await _sut.ImprimirLiquidacionAsync(liquidacion);

        // Assert
        var archivo = Directory.GetFiles(_testDirectory, "liquidacion_15_*.txt").Should().ContainSingle().Subject;
        var lineas = await File.ReadAllLinesAsync(archivo);
        lineas.Should().Contain(l => l.Contains("LIQUIDACIÓN DE CUENTA CORRIENTE"));
        lineas.Should().Contain(l => l.Contains("SUBTOTAL:") && l.Contains("2.500,00"));
        lineas.Should().Contain(l => l.Contains("#00000011 (fuera de fact.)") && l.Contains("700,00"));
        lineas.Should().Contain(l => l.Contains("TOTAL LIQUIDADO:") && l.Contains("3.200,00"));
        lineas.Should().Contain(l => l.Contains("PAGADO A CUENTA:") && l.Contains("200,00"));
        lineas.Should().Contain(l => l.Contains("COBRADO (Efectivo):") && l.Contains("3.000,00"));
        lineas.Should().Contain(l => l.Contains("NO VÁLIDO COMO FACTURA"));
        lineas.Should().OnlyContain(l => l.Length <= 42);
    }

    [Fact]
    public async Task ImprimirTicketVentaAsync_VentaValida_GeneraArchivoTxtConFormatoCorrecto()
    {
        // Arrange
        var venta = new VentaResponseDto
        {
            IdVenta = 42,
            IdTurno = 1,
            IdUsuario = 3,
            ClienteNombre = "Juan Perez",
            IdPresupuestoOrigen = null,
            FechaHora = new DateTime(2026, 9, 8, 15, 30, 0, DateTimeKind.Utc),
            Subtotal = 3400.00m,
            Descuento = 400.00m,
            Total = 3000.00m,
            Items = new List<DetalleVentaDto>
            {
                new()
                {
                    IdArticulo = 10,
                    Descripcion = "Cuaderno Espiral A4 Rivadavia",
                    Cantidad = 2,
                    PrecioUnitario = 1500.00m
                },
                new()
                {
                    IdArticulo = 11,
                    Descripcion = "Lapicera Azul BIC",
                    Cantidad = 1,
                    PrecioUnitario = 400.00m
                }
            },
            Pagos = new List<PagoVentaDto>
            {
                new()
                {
                    MedioPago = MedioPagoEnum.Efectivo,
                    Monto = 3000.00m,
                    ReferenciaPago = null,
                    MontoRecibido = 3500.00m,
                    Vuelto = 500.00m
                }
            }
        };

        // Act
        await _sut.ImprimirTicketVentaAsync(venta);

        // Assert
        _sut.UltimoArchivoGenerado.Should().NotBeNullOrWhiteSpace();
        File.Exists(_sut.UltimoArchivoGenerado).Should().BeTrue();

        string contenido = await File.ReadAllTextAsync(_sut.UltimoArchivoGenerado!);
        contenido.Should().Contain("LIBRERÍA RETAIL TEST");
        contenido.Should().Contain("TICKET DE VENTA");
        contenido.Should().Contain("#00000042");
        contenido.Should().Contain("Juan Perez");
        contenido.Should().Contain("Cuaderno Espiral A4 Rivadavia");
        contenido.Should().Contain("Lapicera Azul BIC");
        contenido.Should().Contain("TOTAL:");
        contenido.Should().Contain("Efectivo");
        contenido.Should().Contain("VUELTO ENTREGADO");
        contenido.Should().Contain("COMPROBANTE NO FISCAL");
    }

    [Fact]
    public async Task ImprimirReciboCobranzaAsync_CobranzaValida_GeneraReciboDuplicadoConSaldos()
    {
        // Arrange
        var cobranza = new CobranzaResultadoDto
        {
            IdCobranza = 15,
            IdCliente = 7,
            ClienteNombre = "Escuela Normal Nro 1",
            FechaHora = new DateTime(2026, 9, 8, 16, 0, 0, DateTimeKind.Utc),
            MedioPago = MedioPagoEnum.TransferenciaQr,
            MontoAbonado = 12000.00m,
            SaldoAnterior = 25000.00m,
            NuevoSaldo = 13000.00m,
            Referencia = "TRF-987654"
        };

        // Act
        await _sut.ImprimirReciboCobranzaAsync(cobranza);

        // Assert
        _sut.UltimoArchivoGenerado.Should().NotBeNullOrWhiteSpace();
        File.Exists(_sut.UltimoArchivoGenerado).Should().BeTrue();

        string contenido = await File.ReadAllTextAsync(_sut.UltimoArchivoGenerado!);
        contenido.Should().Contain("RECIBO OFICIAL DE COBRANZA");
        contenido.Should().Contain("#00000015");
        contenido.Should().Contain("Escuela Normal Nro 1");
        contenido.Should().Contain("TransferenciaQr");
        contenido.Should().Contain("TRF-987654");
        contenido.Should().Contain("SALDO ANTERIOR:");
        contenido.Should().Contain("MONTO ABONADO:");
        contenido.Should().Contain("NUEVO SALDO DEUDOR:");
        contenido.Should().Contain("Documento cancelatorio no fiscal");
    }

    [Fact]
    public async Task ImprimirActaArqueoAsync_ArqueoValido_GeneraActaConDiferenciasYVentasElectronicas()
    {
        // Arrange
        var arqueo = new ResultadoArqueoDto
        {
            IdTurno = 5,
            SaldoInicial = 5000.00m,
            TotalVentasEfectivo = 25000.00m,
            TotalIngresosEfectivo = 1500.00m,
            TotalEgresosEfectivo = 500.00m,
            SaldoTeoricoEfectivo = 31000.00m,
            SaldoDeclaradoEfectivo = 31000.00m,
            DiferenciaEfectivo = 0.00m,
            TotalVentasElectronicas = 18500.00m,
            MontoRetenidoEnCaja = 5000.00m,
            FechaCierre = new DateTime(2026, 9, 8, 22, 0, 0, DateTimeKind.Utc)
        };

        // Act
        await _sut.ImprimirActaArqueoAsync(arqueo);

        // Assert
        _sut.UltimoArchivoGenerado.Should().NotBeNullOrWhiteSpace();
        File.Exists(_sut.UltimoArchivoGenerado).Should().BeTrue();

        string contenido = await File.ReadAllTextAsync(_sut.UltimoArchivoGenerado!);
        contenido.Should().Contain("ACTA DE ARQUEO Y CIERRE DE CAJA");
        contenido.Should().Contain("#000005");
        contenido.Should().Contain("SALDO TEÓRICO EFECTIVO:");
        contenido.Should().Contain("SALDO DECLARADO:");
        contenido.Should().Contain("DIFERENCIA (EXACTO):");
        contenido.Should().Contain("Total Cobros Electrónicos:");
        contenido.Should().Contain("Monto Retenido en Gaveta:");
        contenido.Should().Contain("Firma Cajero:");
    }

    [Fact]
    public async Task ImprimirPresupuestoAsync_PresupuestoValido_GeneraCotizacionConPreciosPactados()
    {
        // Arrange
        var presupuesto = new PresupuestoDto
        {
            IdPresupuesto = 8,
            IdUsuario = 2,
            UsuarioNombre = "pfernandez",
            IdCliente = 3,
            ClienteNombre = "Instituto Rivadavia",
            FechaEmision = new DateTime(2026, 9, 8, 10, 0, 0, DateTimeKind.Utc),
            FechaVencimiento = new DateOnly(2026, 9, 23),
            EstaVigente = true,
            Titulo = "Nota interna del comercio",
            Subtotal = 15000.00m,
            Descuento = 0.00m,
            Total = 15000.00m,
            Estado = EstadoPresupuestoEnum.Pendiente,
            Items = new List<DetallePresupuestoDto>
            {
                new()
                {
                    IdArticulo = 20,
                    Descripcion = "Caja Marcadores al Agua x12",
                    Cantidad = 3,
                    PrecioUnitarioPactado = 5000.00m
                }
            }
        };

        // Act
        await _sut.ImprimirPresupuestoAsync(presupuesto);

        // Assert
        _sut.UltimoArchivoGenerado.Should().NotBeNullOrWhiteSpace();
        File.Exists(_sut.UltimoArchivoGenerado).Should().BeTrue();

        string contenido = await File.ReadAllTextAsync(_sut.UltimoArchivoGenerado!);
        contenido.Should().Contain("PRESUPUESTO COMERCIAL");
        contenido.Should().Contain("#00000008");
        contenido.Should().Contain("Instituto Rivadavia");
        contenido.Should().Contain("pfernandez");
        contenido.Should().Contain("Caja Marcadores al Agua x12");
        contenido.Should().Contain("DOCUMENTO NO VÁLIDO COMO FACTURA");
        contenido.Should().Contain("Precios pactados válidos hasta el 23/09/2026");
        contenido.Should().NotContain("Nota interna del comercio", "el título es de uso interno (PS-20)");
        contenido.Should().Contain("No reserva ni garantiza stock físico");
    }

    [Fact]
    public async Task ImprimirPresupuestoAsync_ConDescuentos_ImprimeImporteBrutoYDescuentoDeLaLinea()
    {
        var presupuesto = new PresupuestoDto
        {
            IdPresupuesto = 9,
            IdUsuario = 2,
            FechaEmision = new DateTime(2026, 9, 8, 10, 0, 0, DateTimeKind.Utc),
            FechaVencimiento = new DateOnly(2026, 9, 23),
            Subtotal = 900m,
            DescuentoItems = 100m,
            Descuento = 90m,
            Total = 810m,
            Estado = EstadoPresupuestoEnum.Pendiente,
            EstaVigente = true,
            Items =
            [
                new DetallePresupuestoDto
                {
                    IdArticulo = 20,
                    Descripcion = "Cuaderno",
                    Cantidad = 2,
                    PrecioUnitarioPactado = 500m,
                    Descuento = new DescuentoDto(TipoDescuentoEnum.Monto, 100m)
                }
            ]
        };

        await _sut.ImprimirPresupuestoAsync(presupuesto);

        var contenido = await File.ReadAllTextAsync(_sut.UltimoArchivoGenerado!);
        var cultura = System.Globalization.CultureInfo.GetCultureInfo("es-AR");
        contenido.Should().Contain("Descuento $");
        contenido.Should().Contain($"-{100m.ToString("C2", cultura)}".Replace(",00", string.Empty));
    }

    [Fact]
    public async Task ImprimirListaAsync_ConArticuloNoDisponible_ImprimeNombreLeyendaYSoloLosDisponibles()
    {
        // Arrange
        var lista = new ListaDto
        {
            IdLista = 4,
            Nombre = "3.º Grado Colegio N",
            FechaModificacion = new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc),
            TotalEstimado = 3600.00m,
            Renglones = new List<RenglonListaDto>
            {
                new()
                {
                    IdArticulo = 1,
                    Descripcion = "Cuaderno rayado",
                    Cantidad = 3,
                    PrecioActual = 1200.00m,
                    Subtotal = 3600.00m,
                    EstaDisponible = true
                },
                new()
                {
                    IdArticulo = 2,
                    Descripcion = "Lápiz descatalogado",
                    Cantidad = 5,
                    PrecioActual = 100.00m,
                    Subtotal = 500.00m,
                    EstaDisponible = false
                }
            }
        };

        // Act
        await _sut.ImprimirListaAsync(lista, new DateOnly(2026, 11, 19));

        // Assert
        _sut.UltimoArchivoGenerado.Should().NotBeNullOrWhiteSpace();
        string contenido = await File.ReadAllTextAsync(_sut.UltimoArchivoGenerado!);
        contenido.Should().Contain("3.º Grado Colegio N");
        contenido.Should().Contain("Precios al 19/11/2026, sujetos a modificación");
        contenido.Should().Contain("Cuaderno rayado");
        contenido.Should().NotContain("Lápiz descatalogado", "los artículos dados de baja no se imprimen (L-13)");
        contenido.Should().Contain("DOCUMENTO NO VÁLIDO COMO FACTURA");
    }

    [Fact]
    public async Task ImprimirPresupuestoAsync_VigenciaDeTreintaDias_ImprimeLaFechaRealDeVencimientoYNoUnPlazoFijo()
    {
        // Arrange: con vigencia editable (PS-10), un plazo fijo de "15 días" sería falso
        var presupuesto = new PresupuestoDto
        {
            IdPresupuesto = 9,
            IdUsuario = 2,
            FechaEmision = new DateTime(2026, 11, 2, 15, 0, 0, DateTimeKind.Utc),
            FechaVencimiento = new DateOnly(2026, 12, 2),
            EstaVigente = true,
            Titulo = "Lista escolar reservada",
            Subtotal = 1000m,
            Descuento = 0m,
            Total = 1000m,
            Estado = EstadoPresupuestoEnum.Pendiente,
            Items = new List<DetallePresupuestoDto>
            {
                new() { IdArticulo = 1, Descripcion = "Cuaderno", Cantidad = 1, PrecioUnitarioPactado = 1000m }
            }
        };

        // Act
        await _sut.ImprimirPresupuestoAsync(presupuesto);

        // Assert
        string contenido = await File.ReadAllTextAsync(_sut.UltimoArchivoGenerado!);
        contenido.Should().Contain("Fecha Vencimiento: 02/12/2026");
        contenido.Should().Contain("Precios pactados válidos hasta el 02/12/2026");
        contenido.Should().NotContain("15 días");
        contenido.Should().Contain("DOCUMENTO NO VÁLIDO COMO FACTURA");
        contenido.Should().NotContain("Lista escolar reservada", "el título es de uso interno (PS-20)");
    }

    // ---------- Ticket fiscal (FE-03, FE-22, FE-34) ----------

    private static DatosFiscalesTicketDto CrearDatosFiscales(
        TipoComprobanteFiscalEnum tipo,
        EstadoComprobanteFiscalEnum estado = EstadoComprobanteFiscalEnum.Autorizado,
        decimal ivaContenido = 520.66m,
        CondicionFiscalEmisorEnum condicionEmisor = CondicionFiscalEmisorEnum.ResponsableInscripto,
        TipoDocumentoEnum? tipoDocumentoReceptor = null,
        string? numeroDocumentoReceptor = null,
        CondicionIvaEnum condicionIvaReceptor = CondicionIvaEnum.ConsumidorFinal)
    {
        bool autorizado = estado == EstadoComprobanteFiscalEnum.Autorizado;
        return new DatosFiscalesTicketDto
        {
            Comprobante = new ComprobanteFiscalDto
            {
                IdComprobante = 5,
                IdVenta = 42,
                TipoComprobante = tipo,
                PuntoVenta = 3,
                NumeroComprobante = autorizado ? 1234 : null,
                Estado = estado,
                Cae = autorizado ? "74123456789012" : null,
                FechaVtoCae = autorizado ? new DateOnly(2026, 10, 25) : null,
                FechaComprobante = autorizado ? new DateOnly(2026, 10, 15) : null,
                ImporteTotal = 3000m,
                CantidadIntentos = 1
            },
            CuitEmisor = "30112233449",
            CondicionFiscalEmisor = condicionEmisor,
            ReceptorTipoDocumento = tipoDocumentoReceptor,
            ReceptorNumeroDocumento = numeroDocumentoReceptor,
            ReceptorCondicionIva = condicionIvaReceptor,
            IvaContenido = ivaContenido
        };
    }

    private async Task<string> ImprimirVentaConAsync(DatosFiscalesTicketDto? datosFiscales, string cliente = "Consumidor Final")
    {
        var venta = new VentaResponseDto
        {
            IdVenta = 42,
            IdTurno = 1,
            IdUsuario = 3,
            ClienteNombre = cliente,
            FechaHora = new DateTime(2026, 10, 15, 15, 30, 0, DateTimeKind.Utc),
            Subtotal = 3000m,
            Descuento = 0m,
            Total = 3000m,
            Items = [new DetalleVentaDto { IdArticulo = 10, Descripcion = "Cuaderno", Cantidad = 2, PrecioUnitario = 1500m }],
            Pagos = [new PagoVentaDto { MedioPago = MedioPagoEnum.Efectivo, Monto = 3000m }],
            DatosFiscales = datosFiscales
        };

        await _sut.ImprimirTicketVentaAsync(venta);

        return await File.ReadAllTextAsync(_sut.UltimoArchivoGenerado!);
    }

    [Fact]
    public async Task ImprimirTicketVentaAsync_FacturaBAutorizada_ImprimeEncabezadoFiscalIvaContenidoCaeYQr()
    {
        // Arrange
        var datos = CrearDatosFiscales(TipoComprobanteFiscalEnum.FacturaB);

        // Act
        string contenido = await ImprimirVentaConAsync(datos);

        // Assert
        contenido.Should().Contain("CUIT: 30-11223344-9");
        contenido.Should().Contain("Responsable Inscripto");
        contenido.Should().Contain("FACTURA B   Cód. 06");
        contenido.Should().Contain("N.º 00003-00001234");
        contenido.Should().Contain("Fecha:       15/10/2026");
        contenido.Should().Contain("Cond. IVA:   Consumidor Final");
        contenido.Should().Contain("Régimen de Transparencia Fiscal");
        contenido.Should().Contain("Ley 27.743");
        contenido.Should().MatchRegex(@"IVA Contenido:\s+\$\s*520,66");
        contenido.Should().Contain("Otros Impuestos Nacionales Indirectos:");
        contenido.Should().Contain("CAE: 74123456789012");
        contenido.Should().Contain("Vto. CAE: 25/10/2026");
        contenido.Should().Contain("QR: " + CodigoQrFiscal.Generar(datos));
        contenido.Should().NotContain("COMPROBANTE NO FISCAL");
        contenido.Should().NotContain("NO VÁLIDO COMO FACTURA");
        contenido.Should().NotContain("TICKET DE VENTA");
    }

    [Fact]
    public async Task ImprimirTicketVentaAsync_FacturaAAutorizada_DiscriminaNetoEIvaYMuestraElReceptor()
    {
        // Arrange
        var datos = CrearDatosFiscales(
            TipoComprobanteFiscalEnum.FacturaA,
            ivaContenido: 520.66m,
            tipoDocumentoReceptor: TipoDocumentoEnum.Cuit,
            numeroDocumentoReceptor: "30712345678",
            condicionIvaReceptor: CondicionIvaEnum.ResponsableInscripto) with
        { ImporteNetoGravado = 2479.34m };

        // Act
        string contenido = await ImprimirVentaConAsync(datos, cliente: "Papelera Sur S.A.");

        // Assert
        contenido.Should().Contain("FACTURA A   Cód. 01");
        contenido.Should().Contain("Papelera Sur S.A.");
        contenido.Should().Contain("CUIT:        30-71234567-8");
        contenido.Should().Contain("Cond. IVA:   IVA Responsable Inscripto");
        contenido.Should().MatchRegex(@"NETO GRAVADO:\s+\$\s*2\.479,34");
        contenido.Should().NotContain("EXENTO:", "sin renglones exentos no se imprime la línea");
        contenido.Should().MatchRegex(@"IVA:\s+\$\s*520,66");
        contenido.Should().NotContain("Régimen de Transparencia Fiscal", "ese bloque es solo de la Factura B");
        contenido.Should().Contain("CAE: 74123456789012");
        contenido.Should().Contain("QR: https://www.afip.gob.ar/fe/qr/?p=");
    }

    [Fact]
    public async Task ImprimirTicketVentaAsync_FacturaAConRenglonesExentos_MuestraElExentoAparteDelNeto()
    {
        // Arrange: ejemplo 5.3 del plan sin descuento (cuaderno 21 % y libro exento). El exento no es neto gravado.
        var datos = CrearDatosFiscales(
            TipoComprobanteFiscalEnum.FacturaA,
            ivaContenido: 210m,
            tipoDocumentoReceptor: TipoDocumentoEnum.Cuit,
            numeroDocumentoReceptor: "30712345678",
            condicionIvaReceptor: CondicionIvaEnum.ResponsableInscripto) with
        { ImporteNetoGravado = 1000m, ImporteExento = 1790m };

        // Act
        string contenido = await ImprimirVentaConAsync(datos, cliente: "Papelera Sur S.A.");

        // Assert
        contenido.Should().MatchRegex(@"NETO GRAVADO:\s+\$\s*1\.000,00");
        contenido.Should().MatchRegex(@"IVA:\s+\$\s*210,00");
        contenido.Should().MatchRegex(@"EXENTO:\s+\$\s*1\.790,00");
    }

    [Fact]
    public async Task ImprimirTicketVentaAsync_FacturaCAutorizada_ImprimeMonotributoSinDiscriminarIva()
    {
        // Arrange
        var datos = CrearDatosFiscales(
            TipoComprobanteFiscalEnum.FacturaC,
            ivaContenido: 0m,
            condicionEmisor: CondicionFiscalEmisorEnum.Monotributo);

        // Act
        string contenido = await ImprimirVentaConAsync(datos);

        // Assert
        contenido.Should().Contain("Monotributo");
        contenido.Should().NotContain("Responsable Inscripto");
        contenido.Should().Contain("FACTURA C   Cód. 11");
        contenido.Should().NotContain("NETO GRAVADO");
        contenido.Should().NotContain("Régimen de Transparencia Fiscal");
        contenido.Should().Contain("CAE: 74123456789012");
    }

    [Theory]
    [InlineData(EstadoComprobanteFiscalEnum.PendienteDeEmision)]
    [InlineData(EstadoComprobanteFiscalEnum.Incierto)]
    [InlineData(EstadoComprobanteFiscalEnum.Rechazado)]
    public async Task ImprimirTicketVentaAsync_ComprobanteSinAutorizar_ImprimeLeyendaDeContingenciaSinDatosFiscales(
        EstadoComprobanteFiscalEnum estado)
    {
        // Arrange
        var datos = CrearDatosFiscales(TipoComprobanteFiscalEnum.FacturaB, estado);

        // Act
        string contenido = await ImprimirVentaConAsync(datos);

        // Assert
        contenido.Should().Contain("TICKET DE VENTA");
        contenido.Should().Contain("COMPROBANTE NO VÁLIDO COMO FACTURA");
        contenido.Should().Contain("La factura se emitirá cuando se");
        contenido.Should().Contain("restablezca el servicio fiscal");
        contenido.Should().NotContain("CAE:");
        contenido.Should().NotContain("QR:");
        contenido.Should().NotContain("FACTURA B");
        contenido.Should().NotContain("CUIT:");
    }

    [Fact]
    public async Task ImprimirTicketVentaAsync_SinDatosFiscales_ImprimeDocumentoInternoSinCuit()
    {
        // Act
        string contenido = await ImprimirVentaConAsync(datosFiscales: null);

        // Assert
        contenido.Should().Contain("COMPROBANTE NO FISCAL");
        contenido.Should().Contain("DOCUMENTO INTERNO DE VENTA");
        contenido.Should().NotContain("CUIT:");
        contenido.Should().NotContain("NO VÁLIDO COMO FACTURA");
    }

    [Fact]
    public async Task ImprimirReciboCobranzaAsync_Cualquiera_NoImprimeCuitNiCondicionDelComercio()
    {
        // Arrange (FE-34: los documentos internos no llevan datos fiscales)
        var cobranza = new CobranzaResultadoDto
        {
            IdCobranza = 7,
            IdCliente = 1,
            ClienteNombre = "Juan Perez",
            FechaHora = new DateTime(2026, 10, 15, 15, 30, 0, DateTimeKind.Utc),
            SaldoAnterior = 5000m,
            MontoAbonado = 2000m,
            NuevoSaldo = 3000m,
            MedioPago = MedioPagoEnum.Efectivo
        };

        // Act
        await _sut.ImprimirReciboCobranzaAsync(cobranza);

        // Assert
        string contenido = await File.ReadAllTextAsync(_sut.UltimoArchivoGenerado!);
        contenido.Should().Contain("LIBRERÍA RETAIL TEST");
        contenido.Should().Contain("Calle Falsa 123");
        contenido.Should().NotContain("CUIT");
        contenido.Should().NotContain("Responsable Inscripto");
    }
}
