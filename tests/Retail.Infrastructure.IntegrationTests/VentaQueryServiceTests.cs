using FluentAssertions;
using Retail.Application.DTOs.Ventas;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;
using Retail.Infrastructure.IntegrationTests.TestData;
using Retail.Infrastructure.Persistence.Services;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests;

/// <summary>
/// Listado de la pantalla Ventas (<see cref="VentaQueryService"/>, IU-15, VF-19) contra SQL Server Express: estado fiscal
/// con <c>LEFT JOIN</c>, filtros (incluido «No facturada» como <c>comprobante IS NULL</c>, R-4), orden, paginado y medios
/// de pago, todo resuelto en SQL (Ley 8).
/// </summary>
public class VentaQueryServiceTests : PedidosPruebaBase
{
    private static readonly DateTime AhoraUtc = new(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);

    private int _idTurno;
    private int _secuenciaArticulos;
    private int _secuenciaNumeros;

    public VentaQueryServiceTests()
        : base("VentaQuery")
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();

        _idTurno = await SembrarTurnoAsync(IdUsuario);
    }

    [Fact]
    public async Task ListarAsync_VentaSinComprobante_EsNoFacturadaSinDatosFiscales()
    {
        // Arrange
        var venta = await SembrarVentaAsync();
        var servicio = NuevoServicio();

        // Act
        var fila = (await servicio.ListarAsync(new ConsultaVentasDto())).Items.Single();

        // Assert
        fila.IdVenta.Should().Be(venta.Id);
        fila.EstadoFiscal.Should().Be(EstadoFiscalVentaEnum.NoFacturada);
        fila.TipoComprobante.Should().BeNull();
        fila.NumeroComprobanteFormateado.Should().BeNull();
        fila.Cae.Should().BeNull();
        fila.Cliente.Should().Be("Consumidor Final");
        fila.Total.Should().Be(150m);
        fila.IdTurno.Should().Be(_idTurno);
    }

    [Fact]
    public async Task ListarAsync_VentaAutorizada_ProyectaTipoNumeroFormateadoYCae()
    {
        // Arrange
        var venta = await SembrarVentaAsync(estado: EstadoComprobanteFiscalEnum.Autorizado);
        var servicio = NuevoServicio();

        // Act
        var fila = (await servicio.ListarAsync(new ConsultaVentasDto())).Items.Single();

        // Assert
        fila.IdVenta.Should().Be(venta.Id);
        fila.EstadoFiscal.Should().Be(EstadoFiscalVentaEnum.Autorizada);
        fila.TipoComprobante.Should().Be(TipoComprobanteFiscalEnum.FacturaB);
        fila.NumeroComprobanteFormateado.Should().Be($"00003-{_secuenciaNumeros:D8}");
        fila.Cae.Should().Be("74123456789012");
    }

    [Fact]
    public async Task ListarAsync_VentaConComprobanteIncierto_EsIncierta()
    {
        // Arrange
        await SembrarVentaAsync(estado: EstadoComprobanteFiscalEnum.Incierto);
        var servicio = NuevoServicio();

        // Act
        var fila = (await servicio.ListarAsync(new ConsultaVentasDto())).Items.Single();

        // Assert
        fila.EstadoFiscal.Should().Be(EstadoFiscalVentaEnum.Incierta);
        fila.Cae.Should().BeNull();
    }

    [Fact]
    public async Task ListarAsync_ComprobantesPendienteYRechazado_SeTraducenASusEstados()
    {
        // Arrange
        var pendiente = await SembrarVentaAsync(estado: EstadoComprobanteFiscalEnum.PendienteDeEmision);
        var rechazada = await SembrarVentaAsync(estado: EstadoComprobanteFiscalEnum.Rechazado);
        var servicio = NuevoServicio();

        // Act
        var items = (await servicio.ListarAsync(new ConsultaVentasDto())).Items;

        // Assert
        items.Single(i => i.IdVenta == pendiente.Id).EstadoFiscal.Should().Be(EstadoFiscalVentaEnum.Pendiente);
        items.Single(i => i.IdVenta == pendiente.Id).NumeroComprobanteFormateado.Should().BeNull("todavía no tiene número");
        items.Single(i => i.IdVenta == rechazada.Id).EstadoFiscal.Should().Be(EstadoFiscalVentaEnum.Rechazada);
    }

    [Fact]
    public async Task ListarAsync_FiltroNoFacturada_ListaSoloLasVentasSinComprobante()
    {
        // Arrange
        var sinComprobante = await SembrarVentaAsync();
        await SembrarVentaAsync(estado: EstadoComprobanteFiscalEnum.Autorizado);
        await SembrarVentaAsync(estado: EstadoComprobanteFiscalEnum.Incierto);
        var servicio = NuevoServicio();

        // Act
        var pagina = await servicio.ListarAsync(new ConsultaVentasDto { Estados = [EstadoFiscalVentaEnum.NoFacturada] });

        // Assert
        pagina.Items.Select(i => i.IdVenta).Should().Equal(sinComprobante.Id);
        pagina.Total.Should().Be(1);
    }

    [Fact]
    public async Task ListarAsync_FiltroConVariosEstados_ListaLasDeEsosEstados()
    {
        // Arrange
        var sinComprobante = await SembrarVentaAsync();
        await SembrarVentaAsync(estado: EstadoComprobanteFiscalEnum.Autorizado);
        var incierta = await SembrarVentaAsync(estado: EstadoComprobanteFiscalEnum.Incierto);
        await SembrarVentaAsync(estado: EstadoComprobanteFiscalEnum.Rechazado);
        var servicio = NuevoServicio();

        // Act
        var pagina = await servicio.ListarAsync(new ConsultaVentasDto
        {
            Estados = [EstadoFiscalVentaEnum.NoFacturada, EstadoFiscalVentaEnum.Incierta]
        });

        // Assert
        pagina.Items.Select(i => i.IdVenta).Should().BeEquivalentTo([sinComprobante.Id, incierta.Id]);
        pagina.Total.Should().Be(2);
    }

    [Fact]
    public async Task ListarAsync_FiltroSoloConEstadosDeComprobante_ExcluyeLasNoFacturadas()
    {
        // Arrange
        await SembrarVentaAsync();
        var autorizada = await SembrarVentaAsync(estado: EstadoComprobanteFiscalEnum.Autorizado);
        var servicio = NuevoServicio();

        // Act
        var pagina = await servicio.ListarAsync(new ConsultaVentasDto { Estados = [EstadoFiscalVentaEnum.Autorizada] });

        // Assert
        pagina.Items.Select(i => i.IdVenta).Should().Equal(autorizada.Id);
    }

    [Fact]
    public async Task ListarAsync_FiltroPorTurno_ListaSoloLasVentasDeEseTurno()
    {
        // Arrange
        var idOtroTurno = await SembrarTurnoAsync(await SembrarOtroUsuarioAsync());
        await SembrarVentaAsync();
        var delOtroTurno = await SembrarVentaAsync(idTurno: idOtroTurno);
        var servicio = NuevoServicio();

        // Act
        var pagina = await servicio.ListarAsync(new ConsultaVentasDto { IdTurno = idOtroTurno });

        // Assert
        pagina.Items.Select(i => i.IdVenta).Should().Equal(delOtroTurno.Id);
        pagina.Items.Single().IdTurno.Should().Be(idOtroTurno);
    }

    [Fact]
    public async Task ListarAsync_RangoDeFechas_IncluyeElDiaHastaCompleto()
    {
        // Arrange: día local = UTC-3. 14/11 03:00 UTC es el 14/11 a las 00:00 locales.
        var anterior = await SembrarVentaAsync(fechaUtc: new DateTime(2026, 11, 14, 2, 59, 0, DateTimeKind.Utc));
        var primerInstante = await SembrarVentaAsync(fechaUtc: new DateTime(2026, 11, 14, 3, 0, 0, DateTimeKind.Utc));
        var ultimoInstante = await SembrarVentaAsync(fechaUtc: new DateTime(2026, 11, 16, 2, 59, 0, DateTimeKind.Utc));
        var posterior = await SembrarVentaAsync(fechaUtc: new DateTime(2026, 11, 16, 3, 0, 0, DateTimeKind.Utc));
        var servicio = NuevoServicio();

        // Act
        var pagina = await servicio.ListarAsync(new ConsultaVentasDto
        {
            Desde = new DateOnly(2026, 11, 14),
            Hasta = new DateOnly(2026, 11, 15)
        });

        // Assert
        pagina.Items.Select(i => i.IdVenta).Should().BeEquivalentTo([primerInstante.Id, ultimoInstante.Id]);
        pagina.Items.Select(i => i.IdVenta).Should().NotContain([anterior.Id, posterior.Id]);
    }

    [Fact]
    public async Task ListarAsync_SoloDesde_ListaDesdeEseDiaEnAdelante()
    {
        // Arrange
        await SembrarVentaAsync(fechaUtc: new DateTime(2026, 11, 10, 15, 0, 0, DateTimeKind.Utc));
        var reciente = await SembrarVentaAsync(fechaUtc: new DateTime(2026, 11, 20, 15, 0, 0, DateTimeKind.Utc));
        var servicio = NuevoServicio();

        // Act
        var pagina = await servicio.ListarAsync(new ConsultaVentasDto { Desde = new DateOnly(2026, 11, 15) });

        // Assert
        pagina.Items.Select(i => i.IdVenta).Should().Equal(reciente.Id);
    }

    [Fact]
    public async Task ListarAsync_FiltroPorCliente_ListaSoloSusVentasConSuNombre()
    {
        // Arrange
        var cliente = ClientesDePrueba.Crear(razonSocialONombre: "Papelera del Sur S.A.");
        Contexto.Clientes.Add(cliente);
        await Contexto.SaveChangesAsync();
        var delCliente = await SembrarVentaAsync(idCliente: cliente.Id);
        await SembrarVentaAsync();
        var servicio = NuevoServicio();

        // Act
        var pagina = await servicio.ListarAsync(new ConsultaVentasDto { IdCliente = cliente.Id });

        // Assert
        pagina.Items.Select(i => i.IdVenta).Should().Equal(delCliente.Id);
        pagina.Items.Single().Cliente.Should().Be("Papelera del Sur S.A.");
    }

    [Fact]
    public async Task ListarAsync_FiltroPorNumeroDeVenta_ListaSoloEsaVenta()
    {
        // Arrange
        await SembrarVentaAsync();
        var buscada = await SembrarVentaAsync();
        await SembrarVentaAsync();
        var servicio = NuevoServicio();

        // Act
        var pagina = await servicio.ListarAsync(new ConsultaVentasDto { NumeroVenta = buscada.Id });

        // Assert
        pagina.Items.Select(i => i.IdVenta).Should().Equal(buscada.Id);
        pagina.Total.Should().Be(1);
    }

    [Fact]
    public async Task ListarAsync_VariasVentas_OrdenaPorFechaDescendenteYLuegoPorId()
    {
        // Arrange
        var misma1 = await SembrarVentaAsync(fechaUtc: new DateTime(2026, 11, 20, 15, 0, 0, DateTimeKind.Utc));
        var misma2 = await SembrarVentaAsync(fechaUtc: new DateTime(2026, 11, 20, 15, 0, 0, DateTimeKind.Utc));
        var masNueva = await SembrarVentaAsync(fechaUtc: new DateTime(2026, 11, 21, 15, 0, 0, DateTimeKind.Utc));
        var masVieja = await SembrarVentaAsync(fechaUtc: new DateTime(2026, 11, 19, 15, 0, 0, DateTimeKind.Utc));
        var servicio = NuevoServicio();

        // Act
        var pagina = await servicio.ListarAsync(new ConsultaVentasDto());

        // Assert
        pagina.Items.Select(i => i.IdVenta).Should().Equal(masNueva.Id, misma2.Id, misma1.Id, masVieja.Id);
    }

    [Fact]
    public async Task ListarAsync_ConVariasPaginas_PaginaEnSqlYInformaElTotal()
    {
        // Arrange
        var ids = new List<int>();
        for (var i = 0; i < 5; i++)
        {
            ids.Add((await SembrarVentaAsync(fechaUtc: AhoraUtc.AddMinutes(i))).Id);
        }

        var servicio = NuevoServicio();

        // Act
        var primera = await servicio.ListarAsync(new ConsultaVentasDto { Pagina = 1, TamanoPagina = 2 });
        var tercera = await servicio.ListarAsync(new ConsultaVentasDto { Pagina = 3, TamanoPagina = 2 });

        // Assert
        primera.Total.Should().Be(5);
        primera.Items.Select(i => i.IdVenta).Should().Equal(ids[4], ids[3]);
        tercera.Total.Should().Be(5);
        tercera.Items.Select(i => i.IdVenta).Should().Equal(ids[0]);
        tercera.Pagina.Should().Be(3);
        tercera.TamanoPagina.Should().Be(2);
    }

    [Fact]
    public async Task ListarAsync_PagoMixto_InformaCadaMedioUnaSolaVez()
    {
        // Arrange
        var mixta = await SembrarVentaAsync(medios: [MedioPagoEnum.Efectivo, MedioPagoEnum.TarjetaDebito, MedioPagoEnum.Efectivo]);
        var simple = await SembrarVentaAsync(medios: [MedioPagoEnum.TransferenciaQr]);
        var servicio = NuevoServicio();

        // Act
        var items = (await servicio.ListarAsync(new ConsultaVentasDto())).Items;

        // Assert
        items.Single(i => i.IdVenta == mixta.Id).Medios
            .Should().BeEquivalentTo([MedioPagoEnum.Efectivo, MedioPagoEnum.TarjetaDebito]);
        items.Single(i => i.IdVenta == simple.Id).Medios.Should().Equal(MedioPagoEnum.TransferenciaQr);
    }

    [Fact]
    public async Task ListarAsync_VentaDadaDeBaja_NoApareceNiSuma()
    {
        // Arrange
        var visible = await SembrarVentaAsync();
        var dadaDeBaja = await SembrarVentaAsync(estado: EstadoComprobanteFiscalEnum.Autorizado);
        dadaDeBaja.MarkAsDeleted();
        await Contexto.SaveChangesAsync();
        var servicio = NuevoServicio();

        // Act
        var pagina = await servicio.ListarAsync(new ConsultaVentasDto());

        // Assert
        pagina.Items.Select(i => i.IdVenta).Should().Equal(visible.Id);
        pagina.Total.Should().Be(1);
    }

    [Fact]
    public async Task ListarAsync_ComprobanteConNumero_FormateaPuntoDeVentaYNumeroConCeros()
    {
        // Arrange
        await SembrarVentaAsync(estado: EstadoComprobanteFiscalEnum.Incierto, numeroComprobante: 127);
        var servicio = NuevoServicio();

        // Act
        var fila = (await servicio.ListarAsync(new ConsultaVentasDto())).Items.Single();

        // Assert
        fila.NumeroComprobanteFormateado.Should().Be("00003-00000127");
    }

    private VentaQueryService NuevoServicio()
    {
        return new VentaQueryService(NuevoContexto(), new RelojArgentina());
    }

    /// <summary>Un segundo usuario: la base admite un solo turno abierto por usuario.</summary>
    private async Task<int> SembrarOtroUsuarioAsync()
    {
        var usuario = Usuario.Crear("cajero.dos", "Luis", "Gomez", "hash-de-prueba", RolUsuarioEnum.Cajero, "luis@example.com");
        Contexto.Usuarios.Add(usuario);
        await Contexto.SaveChangesAsync();
        return usuario.Id;
    }

    private async Task<int> SembrarTurnoAsync(int idUsuario)
    {
        var idTerminal = await TerminalesDePrueba.SembrarAsync(Contexto);
        var turno = TurnoCaja.Abrir(idUsuario, idTerminal, 1000m);
        Contexto.TurnosCaja.Add(turno);
        await Contexto.SaveChangesAsync();
        return turno.Id;
    }

    /// <summary>
    /// Siembra una venta de un artículo ($ 150) y, si se pide un estado, su comprobante. El instante de la venta se fija
    /// escribiendo la propiedad con el Change Tracker, porque el dominio siempre la inicializa con el reloj.
    /// </summary>
    private async Task<Venta> SembrarVentaAsync(
        EstadoComprobanteFiscalEnum? estado = null,
        int? idCliente = null,
        int? idTurno = null,
        DateTime? fechaUtc = null,
        IReadOnlyList<MedioPagoEnum>? medios = null,
        int? numeroComprobante = null)
    {
        var secuencia = ++_secuenciaArticulos;
        var articulo = new Articulo
        {
            Descripcion = $"Artículo venta {secuencia}",
            CodigoBarras = $"779300000{secuencia:D4}",
            CostoReposicion = 100m,
            PorcentajeGanancia = 50m,
            PrecioVenta = 150m,
            StockActual = 100,
            StockMinimo = 1
        };
        Contexto.Articulos.Add(articulo);
        await Contexto.SaveChangesAsync();

        var venta = Venta.Registrar(idTurno ?? _idTurno, IdUsuario, idCliente);
        venta.AgregarItem(articulo.Id, 1, articulo.PrecioVenta, articulo.CostoReposicion, articulo.TratamientoIva);

        var mediosDePago = medios ?? [MedioPagoEnum.Efectivo];
        foreach (var medio in mediosDePago)
        {
            venta.ImputarPago(medio, venta.Total / mediosDePago.Count);
        }

        Contexto.Ventas.Add(venta);

        if (fechaUtc is DateTime fecha)
        {
            Contexto.Entry(venta).Property(v => v.FechaHora).CurrentValue = fecha;
        }

        await Contexto.SaveChangesAsync();

        if (estado is EstadoComprobanteFiscalEnum estadoComprobante)
        {
            await SembrarComprobanteAsync(venta, estadoComprobante, numeroComprobante);
        }

        return venta;
    }

    private async Task SembrarComprobanteAsync(Venta venta, EstadoComprobanteFiscalEnum estado, int? numeroComprobante)
    {
        var comprobante = ComprobanteFiscal.Crear(
            venta.Id, TipoComprobanteFiscalEnum.FacturaB, 3, ReceptorFiscal.ConsumidorFinalAnonimo(), venta.Total);

        if (estado != EstadoComprobanteFiscalEnum.PendienteDeEmision)
        {
            _secuenciaNumeros = numeroComprobante ?? ++_secuenciaNumeros;
            comprobante.ReservarNumero(_secuenciaNumeros, AhoraUtc);
        }

        switch (estado)
        {
            case EstadoComprobanteFiscalEnum.Autorizado:
                comprobante.Autorizar("74123456789012", new DateOnly(2026, 12, 8), new DateOnly(2026, 11, 28), AhoraUtc);
                break;
            case EstadoComprobanteFiscalEnum.Rechazado:
                comprobante.Rechazar("Documento inválido", AhoraUtc);
                break;
        }

        Contexto.ComprobantesFiscales.Add(comprobante);
        await Contexto.SaveChangesAsync();
    }

    /// <summary>Reloj con la hora de Argentina (UTC-3, sin horario de verano) para que el filtro por día sea determinista.</summary>
    private sealed class RelojArgentina : TimeProvider
    {
        private static readonly TimeZoneInfo Zona =
            TimeZoneInfo.CreateCustomTimeZone("Argentina de prueba", TimeSpan.FromHours(-3), "Argentina", "Argentina");

        public override TimeZoneInfo LocalTimeZone => Zona;
    }
}
