using FluentAssertions;
using Retail.Application.DTOs.Fiscal;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;
using Retail.Infrastructure.IntegrationTests.TestData;
using Retail.Infrastructure.Persistence.Services;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests;

/// <summary>
/// Consulta de la Consola Fiscal (<see cref="ComprobanteFiscalQueryService"/>, IU-07, RF-18) contra SQL Server Express:
/// filtro por estado, orden por fecha de la venta, paginado y nombre del cliente, todo resuelto en SQL (Ley 8).
/// </summary>
public class ComprobanteFiscalQueryServiceTests : PedidosPruebaBase
{
    private static readonly DateTime AhoraUtc = new(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);

    private int _idTurno;
    private int _secuenciaArticulos;
    private int _secuenciaNumeros;

    public ComprobanteFiscalQueryServiceTests()
        : base("ComprobanteQuery")
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();

        var idTerminal = await TerminalesDePrueba.SembrarAsync(Contexto);
        var turno = TurnoCaja.Abrir(IdUsuario, idTerminal, 1000m);
        Contexto.TurnosCaja.Add(turno);
        await Contexto.SaveChangesAsync();
        _idTurno = turno.Id;
    }

    [Fact]
    public async Task ListarNoAutorizadosAsync_SinEstados_ListaTodosMenosLosAutorizados()
    {
        // Arrange
        var pendiente = await SembrarAsync(EstadoComprobanteFiscalEnum.PendienteDeEmision);
        var incierto = await SembrarAsync(EstadoComprobanteFiscalEnum.Incierto);
        var rechazado = await SembrarAsync(EstadoComprobanteFiscalEnum.Rechazado);
        await SembrarAsync(EstadoComprobanteFiscalEnum.Autorizado);
        var servicio = new ComprobanteFiscalQueryService(NuevoContexto());

        // Act
        var pagina = await servicio.ListarNoAutorizadosAsync(new ConsultaComprobantesFiscalesDto());

        // Assert
        pagina.TotalRegistros.Should().Be(3);
        pagina.Items.Select(i => i.IdComprobante).Should().BeEquivalentTo([pendiente.Id, incierto.Id, rechazado.Id]);
        pagina.Items.Should().NotContain(i => i.Estado == EstadoComprobanteFiscalEnum.Autorizado);
    }

    [Fact]
    public async Task ListarNoAutorizadosAsync_ConEstados_FiltraSoloEsosEstados()
    {
        // Arrange
        await SembrarAsync(EstadoComprobanteFiscalEnum.PendienteDeEmision);
        var incierto = await SembrarAsync(EstadoComprobanteFiscalEnum.Incierto);
        await SembrarAsync(EstadoComprobanteFiscalEnum.Rechazado);
        var servicio = new ComprobanteFiscalQueryService(NuevoContexto());

        // Act
        var pagina = await servicio.ListarNoAutorizadosAsync(
            new ConsultaComprobantesFiscalesDto { Estados = [EstadoComprobanteFiscalEnum.Incierto] });

        // Assert
        pagina.Items.Select(i => i.IdComprobante).Should().Equal(incierto.Id);
        pagina.TotalRegistros.Should().Be(1);
    }

    [Fact]
    public async Task ListarNoAutorizadosAsync_ConVariosComprobantes_OrdenaPorFechaDeLaVentaDescendente()
    {
        // Arrange
        var ids = new List<int>();
        for (var i = 0; i < 4; i++)
        {
            ids.Add((await SembrarAsync(EstadoComprobanteFiscalEnum.Incierto)).Id);
        }

        var servicio = new ComprobanteFiscalQueryService(NuevoContexto());

        // Act
        var pagina = await servicio.ListarNoAutorizadosAsync(new ConsultaComprobantesFiscalesDto());

        // Assert
        pagina.Items.Select(i => i.IdComprobante).Should().Equal(ids.AsEnumerable().Reverse());
        pagina.Items.Select(i => i.FechaVenta).Should().BeInDescendingOrder();
    }

    [Fact]
    public async Task ListarNoAutorizadosAsync_ConVariasPaginas_PaginaEnSql()
    {
        // Arrange
        var ids = new List<int>();
        for (var i = 0; i < 5; i++)
        {
            ids.Add((await SembrarAsync(EstadoComprobanteFiscalEnum.PendienteDeEmision)).Id);
        }

        var servicio = new ComprobanteFiscalQueryService(NuevoContexto());

        // Act
        var primera = await servicio.ListarNoAutorizadosAsync(new ConsultaComprobantesFiscalesDto { Pagina = 1, TamanoPagina = 2 });
        var tercera = await servicio.ListarNoAutorizadosAsync(new ConsultaComprobantesFiscalesDto { Pagina = 3, TamanoPagina = 2 });

        // Assert
        primera.TotalRegistros.Should().Be(5);
        primera.TotalPaginas.Should().Be(3);
        primera.Items.Select(i => i.IdComprobante).Should().Equal(ids[4], ids[3]);
        tercera.Items.Select(i => i.IdComprobante).Should().Equal(ids[0]);
        tercera.PaginaActual.Should().Be(3);
    }

    [Fact]
    public async Task ListarNoAutorizadosAsync_ConClienteYSinCliente_InformaSuNombreOConsumidorFinal()
    {
        // Arrange
        var cliente = ClientesDePrueba.Crear(razonSocialONombre: "Papelera del Sur S.A.");
        Contexto.Clientes.Add(cliente);
        await Contexto.SaveChangesAsync();
        var conCliente = await SembrarAsync(EstadoComprobanteFiscalEnum.Incierto, cliente.Id);
        var sinCliente = await SembrarAsync(EstadoComprobanteFiscalEnum.Incierto);
        var servicio = new ComprobanteFiscalQueryService(NuevoContexto());

        // Act
        var pagina = await servicio.ListarNoAutorizadosAsync(new ConsultaComprobantesFiscalesDto());

        // Assert
        pagina.Items.Single(i => i.IdComprobante == conCliente.Id).ClienteNombre.Should().Be("Papelera del Sur S.A.");
        pagina.Items.Single(i => i.IdComprobante == sinCliente.Id).ClienteNombre.Should().Be("Consumidor Final");
    }

    [Fact]
    public async Task ListarNoAutorizadosAsync_Incierto_ProyectaLosDatosDelComprobanteYDeLaVenta()
    {
        // Arrange
        var incierto = await SembrarAsync(EstadoComprobanteFiscalEnum.Incierto);
        var servicio = new ComprobanteFiscalQueryService(NuevoContexto());

        // Act
        var item = (await servicio.ListarNoAutorizadosAsync(new ConsultaComprobantesFiscalesDto())).Items.Single();

        // Assert
        item.IdComprobante.Should().Be(incierto.Id);
        item.IdVenta.Should().Be(incierto.IdVenta);
        item.TipoComprobante.Should().Be(TipoComprobanteFiscalEnum.FacturaB);
        item.PuntoVenta.Should().Be(3);
        item.NumeroComprobante.Should().Be(incierto.NumeroComprobante);
        item.ImporteTotal.Should().Be(150m);
        item.CantidadIntentos.Should().Be(1);
        item.FechaVenta.Should().NotBeNull();
        item.NumeroFormateado.Should().Be($"00003-{incierto.NumeroComprobante:D8}");
    }

    /// <summary>Siembra una venta y su comprobante en el estado pedido.</summary>
    private async Task<ComprobanteFiscal> SembrarAsync(EstadoComprobanteFiscalEnum estado, int? idCliente = null)
    {
        var numero = ++_secuenciaArticulos;
        var articulo = new Articulo
        {
            Descripcion = $"Artículo consola {numero}",
            CodigoBarras = $"779200000{numero:D4}",
            CostoReposicion = 100m,
            PorcentajeGanancia = 50m,
            PrecioVenta = 150m,
            StockActual = 100,
            StockMinimo = 1
        };
        Contexto.Articulos.Add(articulo);
        await Contexto.SaveChangesAsync();

        var venta = Venta.Registrar(_idTurno, IdUsuario, idCliente);
        venta.AgregarItem(articulo.Id, 1, articulo.PrecioVenta, articulo.CostoReposicion, articulo.TratamientoIva);
        venta.ImputarPago(MedioPagoEnum.Efectivo, venta.Total);
        Contexto.Ventas.Add(venta);
        await Contexto.SaveChangesAsync();

        var comprobante = ComprobanteFiscal.Crear(
            venta.Id, TipoComprobanteFiscalEnum.FacturaB, 3, ReceptorFiscal.ConsumidorFinalAnonimo(), 150m);

        if (estado != EstadoComprobanteFiscalEnum.PendienteDeEmision)
        {
            comprobante.ReservarNumero(++_secuenciaNumeros, AhoraUtc);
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
        return comprobante;
    }
}
