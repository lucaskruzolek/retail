using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.DTOs.Liquidaciones;
using Retail.Application.DTOs.Reportes;
using Retail.Application.DTOs.Ventas;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Services;
using Retail.Application.Services;
using Retail.Application.Validators.Liquidaciones;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Infrastructure.IntegrationTests.TestData;
using Retail.Infrastructure.Persistence.Concurrencia;
using Retail.Infrastructure.Persistence.Context;
using Retail.Infrastructure.Persistence.Repositories;
using Retail.Infrastructure.Persistence.Services;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Services;

/// <summary>
/// Liquidación de cuenta corriente (RF-39) contra SQL Server: persistencia, consultas que la leen y dos terminales a la vez.
/// </summary>
public class LiquidacionIntegrationTests : IAsyncLifetime, IDisposable
{
    private readonly string _dbName = $"RetailDb_Test_Liq_{Guid.NewGuid():N}";
    private readonly List<RetailDbContext> _contextos = [];
    private RetailDbContext _context = null!;
    private int _idUsuario;
    private int _idTurno;
    private int _idCliente;
    private int _idCuaderno;
    private int _idVentaVieja;
    private int _idVentaNueva;

    /// <summary>El cliente debe 1000 (venta vieja) y 2000 (venta nueva); el cuaderno pasó de $1000 a $1300.</summary>
    public async Task InitializeAsync()
    {
        _context = CrearContexto();
        await _context.Database.CrearDesdePlantillaAsync();

        _context.Roles.Add(new Rol { NombreRol = "Cajero", Descripcion = "Atiende el mostrador" });
        await _context.SaveChangesAsync();
        var usuario = Usuario.Crear("cajero1", "Cajero", "Uno", "hash", RolUsuarioEnum.Cajero, null);
        _context.Usuarios.Add(usuario);
        await _context.SaveChangesAsync();

        var terminal = Terminal.Crear("Mostrador", "PC-LIQ");
        terminal.AsignarPuntoVenta(3);
        _context.Terminales.Add(terminal);
        await _context.SaveChangesAsync();
        var turno = TurnoCaja.Abrir(usuario.Id, terminal.Id, 0m);
        _context.TurnosCaja.Add(turno);

        var configuracion = await _context.Set<ConfiguracionComercial>().SingleOrDefaultAsync();
        if (configuracion is null)
        {
            configuracion = new ConfiguracionComercial { Id = ConfiguracionComercial.IdUnico };
            _context.Add(configuracion);
        }

        configuracion.CambiarDatosFiscales(CondicionFiscalEmisorEnum.ResponsableInscripto, "20123456786");

        var cuaderno = new Articulo { Descripcion = "Cuaderno", CostoReposicion = 500m, PorcentajeGanancia = 100m, PrecioVenta = 1000m, StockActual = 50 };
        _context.Articulos.Add(cuaderno);
        var cliente = ClientesDePrueba.Crear(razonSocialONombre: "Escuela N.º 12");
        cliente.HabilitarCuentaCorriente(100_000m);
        cliente.DebitarCuentaCorriente(3000m);
        _context.Clientes.Add(cliente);
        await _context.SaveChangesAsync();

        (_idUsuario, _idTurno, _idCliente, _idCuaderno) = (usuario.Id, turno.Id, cliente.Id, cuaderno.Id);
        _idVentaVieja = await GuardarVentaAsync(1, MedioPagoEnum.CuentaCorriente);
        _idVentaNueva = await GuardarVentaAsync(2, MedioPagoEnum.CuentaCorriente);

        cuaderno.PrecioVenta = 1300m;
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }

    public async Task DisposeAsync()
    {
        await _context.Database.EnsureDeletedAsync();
        Dispose();
    }

    public void Dispose()
    {
        _contextos.ForEach(c => c.Dispose());
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task ObtenerPendientesAsync_ArticuloDadoDeBaja_ConservaElRenglonSinPrecioDeHoy()
    {
        // Arrange
        await _context.Database.ExecuteSqlRawAsync("UPDATE ARTICULOS SET deleted_at = SYSUTCDATETIME()");

        // Act
        var pendientes = await new LiquidacionQueryService(_context).ObtenerPendientesAsync(_idCliente);

        // Assert
        pendientes.Select(v => v.IdVenta).Should().Equal(_idVentaVieja, _idVentaNueva);
        pendientes.SelectMany(v => v.Articulos).Should().HaveCount(2).And.OnlyContain(a => a.PrecioDeHoy == null && a.Descripcion == "Cuaderno");
    }

    [Fact]
    public async Task LiquidarAsync_ConFactura_GuardaTodoYDejaLaCuentaEnCero()
    {
        // Act
        var resultado = await CrearServicio(_context).LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Actualizado, 3900m, facturar: true));

        // Assert
        using var lectura = CrearContexto();
        var liquidacion = await lectura.LiquidacionesCuentaCorriente
            .Include(l => l.Ventas).Include(l => l.Renglones).Include(l => l.Cobranza)
            .SingleAsync(l => l.Id == resultado.IdLiquidacion);
        liquidacion.Ajuste.Should().Be(900m);
        liquidacion.Ventas.Should().HaveCount(2);
        liquidacion.Renglones.Should().HaveCount(2).And.OnlyContain(r => r.PrecioOriginal == 1000m && r.PrecioAplicado == 1300m);
        liquidacion.Cobranza!.Monto.Should().Be(3900m);

        (await lectura.Clientes.SingleAsync(c => c.Id == _idCliente)).SaldoCuentaCorriente.Should().Be(0m);
        (await lectura.TurnosCaja.SingleAsync(t => t.Id == _idTurno)).SaldoTeoricoEfectivo.Should().Be(3900m);
        (await lectura.Ventas.CountAsync(v => v.CuentaCorrienteCanceladaEn == null)).Should().Be(0);

        var comprobante = await lectura.ComprobantesFiscales.SingleAsync();
        comprobante.IdLiquidacion.Should().Be(liquidacion.Id);
        comprobante.ImporteTotal.Should().Be(3900m);
        (await new LiquidacionQueryService(lectura).ObtenerPendientesAsync(_idCliente)).Should().BeEmpty();
    }

    [Fact]
    public async Task Consultas_VentasLiquidadasConFactura_LasMuestranFacturadasYNoLasCuentanDosVeces()
    {
        // Arrange
        await CrearServicio(_context).LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Actualizado, 3900m, facturar: true));
        var comprobante = await _context.ComprobantesFiscales.SingleAsync();

        // Act y Assert: mientras ARCA no la autoriza, aparece en la Consola Fiscal con su cliente y cuenta como no facturada
        var consola = await new ComprobanteFiscalQueryService(_context).ListarNoAutorizadosAsync(new ConsultaComprobantesFiscalesDto());
        var fila = consola.Items.Should().ContainSingle().Subject;
        fila.IdLiquidacion.Should().Be(comprobante.IdLiquidacion);
        fila.IdVenta.Should().BeNull();
        fila.ClienteNombre.Should().Be("Escuela N.º 12");
        var rango = new RangoUtcDto(DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(1), -180);
        (await new MonotributoQueryService(_context).VendidoSinFacturarAsync(rango)).Should().Be(3000m);

        comprobante.ReservarNumero(8, DateTime.UtcNow);
        comprobante.Autorizar("74123456789012", new DateOnly(2027, 1, 10), new DateOnly(2026, 12, 29), DateTime.UtcNow);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act y Assert: autorizada, las dos ventas muestran la misma factura
        var ventas = await new VentaQueryService(_context).ListarAsync(
            new ConsultaVentasDto { Estados = [EstadoFiscalVentaEnum.Autorizada] });
        ventas.Items.Should().HaveCount(2).And.OnlyContain(v =>
            v.IdLiquidacion == comprobante.IdLiquidacion && v.NumeroComprobanteFormateado == "00003-00000008");
        (await new MonotributoQueryService(_context).VendidoSinFacturarAsync(rango)).Should().Be(0m, "la factura única cubre las dos ventas");
    }

    [Fact]
    public async Task ObtenerResumenVentasAsync_LiquidacionDelPeriodo_InformaElAjusteFueraDeLoVendido()
    {
        // Arrange
        await CrearServicio(_context).LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Actualizado, 3900m));

        // Act
        var resumen = await new ReporteQueryService(_context).ObtenerResumenVentasAsync(
            new RangoUtcDto(DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(1), -180));

        // Assert
        resumen.AjustesCuentaCorriente.Should().Be(900m);
        resumen.TotalVendido.Should().Be(3000m);
    }

    [Fact]
    public async Task LiquidarAsync_DosTerminalesALaVez_CobraUnaSolaVez()
    {
        // Arrange
        var servicios = new[] { CrearServicio(CrearContexto()), CrearServicio(CrearContexto()) };

        // Act
        var resultados = await Task.WhenAll(servicios.Select(s => IntentarAsync(
            () => s.LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Original, 3000m)))));

        // Assert
        resultados.Count(error => error is null).Should().Be(1);
        resultados.Single(error => error is not null).Should().Match<Exception>(
            e => e is DomainException || e is ConflictoDeConcurrenciaException);
        using var lectura = CrearContexto();
        (await lectura.LiquidacionesCuentaCorriente.CountAsync()).Should().Be(1);
        (await lectura.CobranzasClientes.CountAsync()).Should().Be(1);
        (await lectura.Clientes.SingleAsync(c => c.Id == _idCliente)).SaldoCuentaCorriente.Should().Be(0m);
    }

    [Fact]
    public async Task AdquirirAsync_CuentaBloqueadaPorOtraTerminal_LanzaConflictoYOtraCuentaNoEspera()
    {
        // Arrange
        await using var tomado = await new SqlServerBloqueoCuentaCorriente(_context).AdquirirAsync(_idCliente);
        var otraTerminal = new SqlServerBloqueoCuentaCorriente(CrearContexto(), TimeSpan.FromMilliseconds(200));

        // Act
        var mismaCuenta = () => otraTerminal.AdquirirAsync(_idCliente);
        await using var otraCuenta = await otraTerminal.AdquirirAsync(_idCliente + 1);

        // Assert
        await mismaCuenta.Should().ThrowAsync<ConflictoDeConcurrenciaException>();
        otraCuenta.Should().NotBeNull();
    }

    [Theory]
    [InlineData("INSERT INTO LIQUIDACIONES_CC_VENTAS (id_liquidacion, id_venta, solo_cobro, importe_original, importe_liquidado, created_at) SELECT id_liquidacion, id_venta, 0, 1, 1, SYSUTCDATETIME() FROM LIQUIDACIONES_CC_VENTAS", "UX_LIQUIDACIONES_CC_VENTAS_id_venta")]
    [InlineData("UPDATE LIQUIDACIONES_CC SET a_cuenta_aplicado = total + 1", "CK_LIQUIDACIONES_CC_Importes")]
    [InlineData("UPDATE LIQUIDACIONES_CC SET total_original = total - 1", "CK_LIQUIDACIONES_CC_ModoPrecio")]
    [InlineData("UPDATE COMPROBANTES_FISCALES SET id_liquidacion = NULL", "CK_COMPROBANTES_FISCALES_Origen")]
    public async Task Base_DatosInconsistentes_LosRechaza(string sql, string restriccion)
    {
        // Arrange
        await CrearServicio(_context).LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Original, 3000m, facturar: true));

        // Act: no pasa por el dominio, así que solo lo frena la base
        var accion = () => _context.Database.ExecuteSqlRawAsync(sql);

        // Assert
        (await accion.Should().ThrowAsync<SqlException>()).WithMessage($"*{restriccion}*");
    }

    private static async Task<Exception?> IntentarAsync(Func<Task> accion)
    {
        try
        {
            await accion();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    private RetailDbContext CrearContexto()
    {
        var contexto = new RetailDbContext(new DbContextOptionsBuilder<RetailDbContext>()
            .UseSqlServer(ServidorDePruebas.CadenaDeConexion(_dbName))
            .Options);
        _contextos.Add(contexto);
        return contexto;
    }

    private static LiquidacionService CrearServicio(RetailDbContext context)
    {
        return new LiquidacionService(
            new LiquidacionQueryService(context),
            new Repository<LiquidacionCuentaCorriente>(context),
            new Repository<Venta>(context),
            new Repository<Cliente>(context),
            new Repository<TurnoCaja>(context),
            new Repository<Terminal>(context),
            new Repository<ConfiguracionComercial>(context),
            new Repository<ComprobanteFiscal>(context),
            new SqlServerBloqueoCuentaCorriente(context),
            new UnitOfWork(context),
            Substitute.For<IFiscalService>(),
            Substitute.For<ITicketPrinterService>(),
            new LiquidarCuentaValidator(),
            new PresupuestoEmisionFiscal(TimeSpan.FromSeconds(12)),
            TimeProvider.System);
    }

    private async Task<int> GuardarVentaAsync(int cantidad, MedioPagoEnum medio)
    {
        var venta = Venta.Registrar(_idTurno, _idUsuario, _idCliente);
        venta.AgregarItem(_idCuaderno, cantidad, 1000m, 500m, TratamientoIvaEnum.Gravado21);
        venta.ImputarPago(medio, venta.Total);
        _context.Ventas.Add(venta);
        await _context.SaveChangesAsync();
        return venta.Id;
    }

    private LiquidarCuentaDto Dto(ModoPrecioLiquidacionEnum modo, decimal total, bool facturar = false)
    {
        return new LiquidarCuentaDto
        {
            IdCliente = _idCliente,
            IdTurno = _idTurno,
            IdUsuario = _idUsuario,
            IdsVentas = [_idVentaVieja, _idVentaNueva],
            ModoPrecio = modo,
            TotalVisto = total,
            ACobrarVisto = total,
            MedioPago = MedioPagoEnum.Efectivo,
            Facturar = facturar,
            Imprimir = false
        };
    }
}
