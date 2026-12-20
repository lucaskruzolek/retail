using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Retail.Application.DTOs.Reportes;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;
using Retail.Infrastructure.IntegrationTests.TestData;
using Retail.Infrastructure.Persistence.Context;
using Retail.Infrastructure.Persistence.Initialization;
using Retail.Infrastructure.Persistence.Services;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Services;

/// <summary>
/// Consultas del monitor del monotributo (Módulo 5.7, MM-09 a MM-14, MM-22, MM-27 y MM-28) contra SQL Server Express. Verifican lo que un
/// test unitario no puede: que EF traduzca la agrupación por año y mes de un <c>DateOnly</c>, los <c>IN</c> de medios de
/// pago y el <c>NOT EXISTS</c> de las ventas sin facturar, y que los registros con borrado lógico no cuenten.
/// </summary>
public class MonotributoQueryServiceTests : IAsyncLifetime, IDisposable
{
    private const int DesfaseArgentina = -180;

    private readonly string _dbName = $"RetailDb_Test_Monotributo_{Guid.NewGuid():N}";
    private RetailDbContext _context = null!;
    private MonotributoQueryService _sut = null!;
    private int _idCajero;
    private int _idTurno;
    private int _idArticulo;
    private int _idProveedor;
    private int _secuencia;

    public async Task InitializeAsync()
    {
        var options = new DbContextOptionsBuilder<RetailDbContext>()
            .UseSqlServer(ServidorDePruebas.CadenaDeConexion(_dbName))
            .Options;
        _context = new RetailDbContext(options);
        await _context.Database.CrearDesdePlantillaAsync();
        _sut = new MonotributoQueryService(_context);

        _context.Roles.Add(new Rol { NombreRol = "Cajero", Descripcion = "Atiende el mostrador" });
        await _context.SaveChangesAsync();

        var cajero = Usuario.Crear("cajero1", "Cajero", "Uno", "hash", RolUsuarioEnum.Cajero, null);
        _context.Usuarios.Add(cajero);
        var proveedor = Proveedor.Crear("Distribuidora Sur", "30-11111111-8");
        _context.Proveedores.Add(proveedor);
        await _context.SaveChangesAsync();

        var idTerminal = await TerminalesDePrueba.SembrarAsync(_context);
        var turno = TurnoCaja.Abrir(cajero.Id, idTerminal, 0m);
        _context.TurnosCaja.Add(turno);
        await _context.SaveChangesAsync();

        _idCajero = cajero.Id;
        _idTurno = turno.Id;
        _idProveedor = proveedor.Id;
        _idArticulo = (await ArticuloAsync("Cuaderno", 1_000m)).Id;
        _context.ChangeTracker.Clear();
    }

    public async Task DisposeAsync()
    {
        await _context.Database.EnsureDeletedAsync();
        await _context.DisposeAsync();
    }

    public void Dispose()
    {
        _context?.Dispose();
        GC.SuppressFinalize(this);
    }

    // ---------- Ingresos facturados por mes (MM-09) ----------

    [Fact]
    public async Task IngresosFacturadosPorMes_SoloSumaLosComprobantesAutorizados()
    {
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Autorizado, 100m, new DateOnly(2026, 10, 5));
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Autorizado, 50m, new DateOnly(2026, 10, 20));
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.PendienteDeEmision, 999m, null);
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Incierto, 888m, null);
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Rechazado, 777m, null);

        var filas = await _sut.IngresosFacturadosPorMesAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        var octubre = filas.Should().ContainSingle().Subject;
        octubre.Anio.Should().Be(2026);
        octubre.Mes.Should().Be(10);
        octubre.Importe.Should().Be(150m);
    }

    [Fact]
    public async Task IngresosFacturadosPorMes_AgrupaPorFechaDelComprobanteYNoPorLaDeLaVenta()
    {
        // La venta es del 30/09 y se facturó el 02/10 (RF-32): cuenta en octubre
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Autorizado, 300m, new DateOnly(2026, 10, 2), fechaVentaUtc: Utc(2026, 9, 30, 15));
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Autorizado, 200m, new DateOnly(2026, 9, 30), fechaVentaUtc: Utc(2026, 9, 30, 15));
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Autorizado, 40m, new DateOnly(2025, 10, 15));

        var filas = await _sut.IngresosFacturadosPorMesAsync(new DateOnly(2025, 1, 1), new DateOnly(2026, 12, 31));

        filas.Select(f => (f.Anio, f.Mes, f.Importe)).Should().Equal(
            (2025, 10, 40m),
            (2026, 9, 200m),
            (2026, 10, 300m));
    }

    [Fact]
    public async Task IngresosFacturadosPorMes_TomaLosExtremosDelRangoInclusive()
    {
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Autorizado, 1m, new DateOnly(2026, 9, 30));
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Autorizado, 10m, new DateOnly(2026, 10, 1));
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Autorizado, 100m, new DateOnly(2026, 10, 15));
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Autorizado, 1_000m, new DateOnly(2026, 10, 16));

        var filas = await _sut.IngresosFacturadosPorMesAsync(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 15));

        filas.Should().ContainSingle().Which.Importe.Should().Be(110m);
    }

    [Fact]
    public async Task IngresosFacturadosPorMes_ExcluyeLosComprobantesConBajaLogica()
    {
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Autorizado, 100m, new DateOnly(2026, 10, 5));
        var idBorrado = (await ComprobanteAsync(EstadoComprobanteFiscalEnum.Autorizado, 900m, new DateOnly(2026, 10, 6))).Id;
        await DarDeBajaComprobanteAsync(idBorrado);

        var filas = await _sut.IngresosFacturadosPorMesAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        filas.Should().ContainSingle().Which.Importe.Should().Be(100m);
    }

    [Fact]
    public async Task PrimeraFechaComprobanteAutorizado_SinComprobantes_DevuelveNull()
    {
        (await _sut.PrimeraFechaComprobanteAutorizadoAsync()).Should().BeNull();
    }

    [Fact]
    public async Task PrimeraFechaComprobanteAutorizado_IgnoraLosNoAutorizadosYLosBorrados()
    {
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Rechazado, 10m, null);
        var idBorrado = (await ComprobanteAsync(EstadoComprobanteFiscalEnum.Autorizado, 10m, new DateOnly(2025, 1, 10))).Id;
        await DarDeBajaComprobanteAsync(idBorrado);
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Autorizado, 10m, new DateOnly(2026, 3, 8));
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Autorizado, 10m, new DateOnly(2026, 5, 2));

        var primera = await _sut.PrimeraFechaComprobanteAutorizadoAsync();

        primera.Should().Be(new DateOnly(2026, 3, 8));
    }

    // ---------- Cobros electrónicos (MM-12) ----------

    [Fact]
    public async Task CobrosElectronicos_SumaTarjetasYQrDeVentasYCobranzasSeparandoEfectivoYCuentaCorriente()
    {
        var idCliente = await ClienteAsync();
        await VenderAsync(
            Utc(2026, 10, 14, 15),
            idCliente,
            (MedioPagoEnum.Efectivo, 500m),
            (MedioPagoEnum.TarjetaDebito, 300m),
            (MedioPagoEnum.CuentaCorriente, 200m));
        await VenderAsync(Utc(2026, 10, 15, 15), null, (MedioPagoEnum.TransferenciaQr, 400m), (MedioPagoEnum.TarjetaCredito, 100m));
        await CobranzaAsync(idCliente, Utc(2026, 10, 16, 15), MedioPagoEnum.TarjetaDebito, 50m);
        await CobranzaAsync(idCliente, Utc(2026, 10, 16, 16), MedioPagoEnum.Efectivo, 70m);
        await CobranzaAsync(idCliente, Utc(2026, 10, 17, 15), MedioPagoEnum.TransferenciaQr, 25m);

        var cobros = await _sut.CobrosElectronicosAsync(RangoLocal(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)));

        cobros.Should().Be(300m + 400m + 100m + 50m + 25m);
    }

    [Fact]
    public async Task CobrosElectronicos_RespetaElRangoUtcYExcluyeLasVentasConBajaLogica()
    {
        var idCliente = await ClienteAsync();
        await VenderAsync(Utc(2026, 10, 14, 15), null, (MedioPagoEnum.TarjetaDebito, 100m));
        // 01/11 00:30 hora argentina = 01/11 03:30 UTC: fuera de octubre
        await VenderAsync(Utc(2026, 11, 1, 3, 30), null, (MedioPagoEnum.TarjetaDebito, 7_000m));
        // 31/10 22:30 hora argentina = 01/11 01:30 UTC: todavía es octubre local
        await VenderAsync(Utc(2026, 11, 1, 1, 30), null, (MedioPagoEnum.TarjetaDebito, 20m));
        var idBorrada = await VenderAsync(Utc(2026, 10, 14, 16), null, (MedioPagoEnum.TarjetaDebito, 9_000m));
        await DarDeBajaVentaAsync(idBorrada);
        await CobranzaAsync(idCliente, Utc(2026, 9, 30, 20), MedioPagoEnum.TarjetaDebito, 5_000m);

        var cobros = await _sut.CobrosElectronicosAsync(RangoLocal(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)));

        cobros.Should().Be(120m);
    }

    [Fact]
    public async Task CobrosElectronicos_SinMovimientos_DevuelveCero()
    {
        var cobros = await _sut.CobrosElectronicosAsync(RangoLocal(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)));

        cobros.Should().Be(0m);
    }

    // ---------- Vendido sin facturar (MM-22) ----------

    [Fact]
    public async Task VendidoSinFacturar_SumaLasVentasSinComprobanteAutorizadoDelRango()
    {
        await VenderAsync(Utc(2026, 10, 10, 15), null, (MedioPagoEnum.Efectivo, 1_000m));
        var facturada = await VenderAsync(Utc(2026, 10, 11, 15), null, (MedioPagoEnum.Efectivo, 2_000m));
        var pendiente = await VenderAsync(Utc(2026, 10, 12, 15), null, (MedioPagoEnum.Efectivo, 3_000m));
        await VenderAsync(Utc(2026, 9, 12, 15), null, (MedioPagoEnum.Efectivo, 5_000m));
        var borrada = await VenderAsync(Utc(2026, 10, 13, 15), null, (MedioPagoEnum.Efectivo, 7_000m));
        await ComprobanteDeVentaAsync(facturada, EstadoComprobanteFiscalEnum.Autorizado, 2_000m, new DateOnly(2026, 10, 11));
        await ComprobanteDeVentaAsync(pendiente, EstadoComprobanteFiscalEnum.PendienteDeEmision, 3_000m, null);
        await DarDeBajaVentaAsync(borrada);

        var sinFacturar = await _sut.VendidoSinFacturarAsync(RangoLocal(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)));

        // La pendiente cuenta: ARCA todavía no la ve
        sinFacturar.Should().Be(1_000m + 3_000m);
    }

    [Fact]
    public async Task VendidoSinFacturar_ConUnComprobanteAutorizadoDadoDeBaja_LaVentaVuelveASerNoFacturada()
    {
        var venta = await VenderAsync(Utc(2026, 10, 11, 15), null, (MedioPagoEnum.Efectivo, 2_000m));
        var comprobante = await ComprobanteDeVentaAsync(venta, EstadoComprobanteFiscalEnum.Autorizado, 2_000m, new DateOnly(2026, 10, 11));
        await DarDeBajaComprobanteAsync(comprobante.Id);

        var sinFacturar = await _sut.VendidoSinFacturarAsync(RangoLocal(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)));

        sinFacturar.Should().Be(2_000m);
    }

    // ---------- Compras (MM-14) ----------

    [Fact]
    public async Task Compras_SumaElTotalPorFechaDeEmisionConLosExtremosInclusive()
    {
        await CompraAsync(new DateTime(2026, 9, 30), cantidad: 1, costo: 1m);
        await CompraAsync(new DateTime(2026, 10, 1), cantidad: 2, costo: 100m);
        await CompraAsync(new DateTime(2026, 10, 15, 18, 30, 0), cantidad: 1, costo: 50m);
        await CompraAsync(new DateTime(2026, 10, 16), cantidad: 1, costo: 5_000m);

        var compras = await _sut.ComprasAsync(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 15));

        compras.Should().Be(250m);
    }

    [Fact]
    public async Task Compras_ExcluyeLasCompraConBajaLogica()
    {
        await CompraAsync(new DateTime(2026, 10, 5), cantidad: 1, costo: 100m);
        var borrada = await CompraAsync(new DateTime(2026, 10, 6), cantidad: 1, costo: 900m);
        var entidad = await _context.Compras.SingleAsync(c => c.Id == borrada);
        entidad.MarkAsDeleted();
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var compras = await _sut.ComprasAsync(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31));

        compras.Should().Be(100m);
    }

    [Fact]
    public async Task Compras_SinCompras_DevuelveCero()
    {
        (await _sut.ComprasAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31))).Should().Be(0m);
    }

    [Fact]
    public async Task Compras_ConUnRemito_SoloSumaLasFacturas()
    {
        // MM-28: ARCA solo ve las facturas emitidas al CUIT del comercio.
        await CompraAsync(new DateTime(2026, 10, 5), cantidad: 1, costo: 100m);
        await CompraAsync(new DateTime(2026, 10, 6), cantidad: 1, costo: 900m, tipo: Compra.TipoRemito);

        var compras = await _sut.ComprasAsync(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31));

        compras.Should().Be(100m);
    }

    [Fact]
    public async Task Compras_ConGastos_SumaLosGastosConFacturaYNoLosRemitosNiLosAnulados()
    {
        // MM-29: la causal es «compras más gastos»; igual que las compras, solo cuentan las facturas.
        await CompraAsync(new DateTime(2026, 10, 5), cantidad: 1, costo: 100m);
        await GastoAsync(new DateTime(2026, 10, 6), 40m);
        await GastoAsync(new DateTime(2026, 10, 7), 900m, tipo: Compra.TipoRemito);
        var anulado = await GastoAsync(new DateTime(2026, 10, 8), 700m);
        await GastoAsync(new DateTime(2026, 11, 1), 5_000m);
        var entidad = await _context.Gastos.SingleAsync(g => g.Id == anulado);
        entidad.MarkAsDeleted();
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var total = await _sut.ComprasAsync(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31));

        total.Should().Be(140m);
    }

    [Fact]
    public async Task ComprasPorDia_ConGastos_SumaComprasYGastosDelMismoDiaYTipo()
    {
        await CompraAsync(new DateTime(2026, 10, 5), cantidad: 1, costo: 100m);
        await GastoAsync(new DateTime(2026, 10, 5, 15, 0, 0), 25m);
        await GastoAsync(new DateTime(2026, 10, 7), 30m);
        await GastoAsync(new DateTime(2026, 10, 7), 60m, tipo: Compra.TipoRemito);

        var facturas = await _sut.ComprasPorDiaAsync(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 9), Compra.TipoFactura);
        var remitos = await _sut.ComprasPorDiaAsync(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 9), Compra.TipoRemito);

        facturas.Select(f => (f.Dia, f.Importe)).Should().Equal(
            (new DateOnly(2026, 10, 5), 125m),
            (new DateOnly(2026, 10, 7), 30m));
        remitos.Select(f => (f.Dia, f.Importe)).Should().Equal((new DateOnly(2026, 10, 7), 60m));
    }

    // ---------- Compras y facturación por día (MM-27) ----------

    [Fact]
    public async Task FacturadoPorDia_AgrupaPorFechaDelComprobanteYSoloCuentaLosAutorizados()
    {
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Autorizado, 100m, new DateOnly(2026, 10, 5));
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Autorizado, 50m, new DateOnly(2026, 10, 5));
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Autorizado, 30m, new DateOnly(2026, 10, 7));
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Autorizado, 1_000m, new DateOnly(2026, 10, 8));
        await ComprobanteAsync(EstadoComprobanteFiscalEnum.Rechazado, 777m, null);

        var filas = await _sut.FacturadoPorDiaAsync(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 7));

        filas.Select(f => (f.Dia, f.Importe)).Should().Equal(
            (new DateOnly(2026, 10, 5), 150m),
            (new DateOnly(2026, 10, 7), 30m));
    }

    [Fact]
    public async Task ComprasPorDia_AgrupaPorDiaDeEmisionYFiltraPorTipoDeComprobante()
    {
        await CompraAsync(new DateTime(2026, 10, 5, 9, 0, 0), cantidad: 1, costo: 100m);
        await CompraAsync(new DateTime(2026, 10, 5, 18, 30, 0), cantidad: 2, costo: 25m);
        await CompraAsync(new DateTime(2026, 10, 9), cantidad: 1, costo: 40m);
        await CompraAsync(new DateTime(2026, 10, 6), cantidad: 1, costo: 900m, tipo: Compra.TipoRemito);
        await CompraAsync(new DateTime(2026, 10, 10), cantidad: 1, costo: 5_000m);

        var facturas = await _sut.ComprasPorDiaAsync(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 9), Compra.TipoFactura);
        var remitos = await _sut.ComprasPorDiaAsync(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 9), Compra.TipoRemito);

        facturas.Select(f => (f.Dia, f.Importe)).Should().Equal(
            (new DateOnly(2026, 10, 5), 150m),
            (new DateOnly(2026, 10, 9), 40m));
        remitos.Select(f => (f.Dia, f.Importe)).Should().Equal((new DateOnly(2026, 10, 6), 900m));
    }

    // ---------- Artículos sobre el precio máximo (MM-13) ----------

    [Fact]
    public async Task ArticulosSobrePrecioMaximo_DevuelveLaCantidadTotalYLosPrimerosDeMayorAMenorPrecio()
    {
        await ArticuloAsync("Barato", 50m);
        await ArticuloAsync("Justo en el máximo", 2_000m);
        var caro = await ArticuloAsync("Atlas", 3_000m);
        var masCaro = await ArticuloAsync("Enciclopedia", 9_000m);
        var medio = await ArticuloAsync("Diccionario", 2_500m);
        var dadoDeBaja = await ArticuloAsync("Discontinuado", 99_000m);
        _context.Articulos.Single(a => a.Id == dadoDeBaja.Id).MarkAsDeleted();
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var (cantidad, primeros) = await _sut.ArticulosSobrePrecioMaximoAsync(2_000m, tope: 2);

        cantidad.Should().Be(3, "el artículo con precio igual al máximo y el dado de baja no cuentan");
        primeros.Select(a => a.Id).Should().Equal(masCaro.Id, caro.Id);
        primeros[0].Descripcion.Should().Be("Enciclopedia");
        primeros[0].PrecioVenta.Should().Be(9_000m);
        primeros.Select(a => a.Id).Should().NotContain(medio.Id);
    }

    [Fact]
    public async Task ArticulosSobrePrecioMaximo_SinArticulosSobreElMaximo_DevuelveCeroYListaVacia()
    {
        var (cantidad, primeros) = await _sut.ArticulosSobrePrecioMaximoAsync(5_000m, tope: 50);

        cantidad.Should().Be(0);
        primeros.Should().BeEmpty();
    }

    // ---------- Escalas ----------

    [Fact]
    public async Task ObtenerEscalaVigente_DevuelveLaDeMayorVigenciaNoPosteriorYConSusOnceCategorias()
    {
        await EscalaAsync(new DateOnly(2030, 2, 1));
        await EscalaAsync(new DateOnly(2030, 8, 1));
        await EscalaAsync(new DateOnly(2031, 2, 1));

        var vigente = await _sut.ObtenerEscalaVigenteAsync(new DateOnly(2030, 10, 15));

        vigente.Should().NotBeNull();
        vigente!.VigenteDesde.Should().Be(new DateOnly(2030, 8, 1));
        vigente.Categorias.Select(c => c.Letra).Should().Equal("ABCDEFGHIJK".ToCharArray());
        vigente.CategoriaMaxima.TopeIngresosAnuales.Should().BeGreaterThan(0m);
    }

    [Fact]
    public async Task ObtenerEscalaVigente_ElMismoDiaDeLaVigencia_YaRige()
    {
        await EscalaAsync(new DateOnly(2030, 8, 1));

        var vigente = await _sut.ObtenerEscalaVigenteAsync(new DateOnly(2030, 8, 1));

        vigente!.VigenteDesde.Should().Be(new DateOnly(2030, 8, 1));
    }

    [Fact]
    public async Task ObtenerEscalaVigente_ConUnaEscalaDadaDeBaja_LaIgnora()
    {
        await EscalaAsync(new DateOnly(2030, 2, 1));
        var baja = await EscalaAsync(new DateOnly(2030, 8, 1));
        var entidad = await _context.EscalasMonotributo.SingleAsync(e => e.Id == baja.Id);
        entidad.MarkAsDeleted();
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var vigente = await _sut.ObtenerEscalaVigenteAsync(new DateOnly(2030, 10, 15));

        vigente!.VigenteDesde.Should().Be(new DateOnly(2030, 2, 1));
    }

    [Fact]
    public async Task ObtenerEscalaVigente_ConFechaAnteriorAToda_DevuelveNull()
    {
        await EscalaAsync(new DateOnly(2030, 2, 1));

        var vigente = await _sut.ObtenerEscalaVigenteAsync(new DateOnly(1999, 1, 1));

        vigente.Should().BeNull();
    }

    [Fact]
    public async Task ListarEscalas_DevuelveLasActivasDeLaMasRecienteALaMasAntiguaConSusCategorias()
    {
        await EscalaAsync(new DateOnly(2030, 8, 1));
        await EscalaAsync(new DateOnly(2031, 2, 1));
        await EscalaAsync(new DateOnly(2030, 2, 1));

        var escalas = await _sut.ListarEscalasAsync();

        escalas.Where(e => e.VigenteDesde.Year >= 2030).Select(e => e.VigenteDesde).Should().Equal(
            new DateOnly(2031, 2, 1),
            new DateOnly(2030, 8, 1),
            new DateOnly(2030, 2, 1));
        escalas.Should().OnlyContain(e => e.Categorias.Count == 11);
    }

    // ---------- Datos de prueba ----------

    private static DateTime Utc(int anio, int mes, int dia, int hora, int minuto = 0)
    {
        return new DateTime(anio, mes, dia, hora, minuto, 0, DateTimeKind.Utc);
    }

    /// <summary>Rango UTC de un período de días locales (UTC-3), como lo arma el servicio.</summary>
    private static RangoUtcDto RangoLocal(DateOnly desde, DateOnly hasta)
    {
        DateTime desdeUtc = desde.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddMinutes(-DesfaseArgentina);
        DateTime hastaUtc = hasta.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddMinutes(-DesfaseArgentina);
        return new RangoUtcDto(desdeUtc, hastaUtc, DesfaseArgentina);
    }

    private async Task<Articulo> ArticuloAsync(string descripcion, decimal precio)
    {
        var articulo = new Articulo
        {
            Descripcion = descripcion,
            CostoReposicion = 1m,
            PorcentajeGanancia = 100m,
            PrecioVenta = precio,
            StockActual = 100,
            StockMinimo = 1
        };
        _context.Articulos.Add(articulo);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
        return articulo;
    }

    private async Task<int> ClienteAsync()
    {
        var cliente = ClientesDePrueba.Crear(tieneCuentaCorriente: true, limiteCredito: 1_000_000m);
        _context.Clientes.Add(cliente);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
        return cliente.Id;
    }

    /// <summary>Registra una venta con los pagos dados y fija su fecha por SQL (FechaHora tiene setter privado).</summary>
    private async Task<int> VenderAsync(DateTime fechaUtc, int? idCliente, params (MedioPagoEnum Medio, decimal Monto)[] pagos)
    {
        var venta = Venta.Registrar(_idTurno, _idCajero, idCliente);
        venta.AgregarItem(_idArticulo, 1, pagos.Sum(p => p.Monto), 1m, TratamientoIvaEnum.Gravado21);
        foreach (var (medio, monto) in pagos)
        {
            venta.ImputarPago(medio, monto);
        }

        _context.Ventas.Add(venta);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        await _context.Database.ExecuteSqlRawAsync(
            "UPDATE VENTAS SET fecha_hora = {0} WHERE id_venta = {1}", fechaUtc, venta.Id);
        return venta.Id;
    }

    private async Task CobranzaAsync(int idCliente, DateTime fechaUtc, MedioPagoEnum medio, decimal monto)
    {
        _context.CobranzasClientes.Add(new CobranzaCliente
        {
            IdCliente = idCliente,
            IdTurno = _idTurno,
            IdUsuario = _idCajero,
            FechaHora = fechaUtc,
            MedioPago = medio,
            Monto = monto
        });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }

    /// <summary>Siembra una venta propia y su comprobante en el estado pedido.</summary>
    private async Task<ComprobanteFiscal> ComprobanteAsync(
        EstadoComprobanteFiscalEnum estado,
        decimal importe,
        DateOnly? fechaComprobante,
        DateTime? fechaVentaUtc = null)
    {
        var idVenta = await VenderAsync(fechaVentaUtc ?? Utc(2026, 10, 1, 15), null, (MedioPagoEnum.Efectivo, importe));
        return await ComprobanteDeVentaAsync(idVenta, estado, importe, fechaComprobante);
    }

    private async Task<ComprobanteFiscal> ComprobanteDeVentaAsync(
        int idVenta,
        EstadoComprobanteFiscalEnum estado,
        decimal importe,
        DateOnly? fechaComprobante)
    {
        var comprobante = ComprobanteFiscal.Crear(
            idVenta, TipoComprobanteFiscalEnum.FacturaC, 3, ReceptorFiscal.ConsumidorFinalAnonimo(), importe);
        var ahora = DateTime.UtcNow;

        if (estado != EstadoComprobanteFiscalEnum.PendienteDeEmision)
        {
            comprobante.ReservarNumero(++_secuencia, ahora);
        }

        switch (estado)
        {
            case EstadoComprobanteFiscalEnum.Autorizado:
                comprobante.Autorizar("74123456789012", new DateOnly(2030, 1, 1), fechaComprobante!.Value, ahora);
                break;
            case EstadoComprobanteFiscalEnum.Rechazado:
                comprobante.Rechazar("Documento inválido", ahora);
                break;
        }

        _context.ComprobantesFiscales.Add(comprobante);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
        return comprobante;
    }

    private async Task<int> CompraAsync(DateTime fechaEmision, int cantidad, decimal costo, string tipo = Compra.TipoFactura)
    {
        var compra = Compra.Registrar(_idProveedor, _idCajero, tipo, $"0001-{++_secuencia:D8}", fechaEmision);
        compra.AgregarDetalle(_idArticulo, cantidad, costo);
        _context.Compras.Add(compra);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
        return compra.Id;
    }

    private async Task<int> GastoAsync(DateTime fechaEmision, decimal monto, string tipo = Compra.TipoFactura)
    {
        var gasto = Gasto.Registrar(
            _idCajero, fechaEmision, monto, CategoriaGastoEnum.ServiciosPublicos, "Gasto de prueba", tipo, $"0002-{++_secuencia:D8}");
        _context.Gastos.Add(gasto);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
        return gasto.Id;
    }

    private async Task<EscalaMonotributo> EscalaAsync(DateOnly vigenteDesde)
    {
        var escala = EscalaMonotributo.Crear(
            vigenteDesde, "Fuente de prueba", 700_000m, 80m, SemilleroEscalaMonotributo.Categorias);
        _context.EscalasMonotributo.Add(escala);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
        return escala;
    }

    private async Task DarDeBajaVentaAsync(int idVenta)
    {
        var venta = await _context.Ventas.SingleAsync(v => v.Id == idVenta);
        venta.MarkAsDeleted();
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }

    private async Task DarDeBajaComprobanteAsync(int idComprobante)
    {
        var comprobante = await _context.ComprobantesFiscales.SingleAsync(c => c.Id == idComprobante);
        comprobante.MarkAsDeleted();
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }
}
