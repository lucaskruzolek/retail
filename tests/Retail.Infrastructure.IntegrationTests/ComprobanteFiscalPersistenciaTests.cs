using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Retail.Application.Exceptions;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;
using Retail.Infrastructure.IntegrationTests.TestData;
using Retail.Infrastructure.Persistence.Context;
using Retail.Infrastructure.Persistence.Repositories;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests;

/// <summary>
/// Persistencia del modelo fiscal del Módulo 5.2 contra SQL Server Express (FE-12, FE-15, FE-16, FE-29): el comprobante
/// como raíz de agregado con la foto del receptor, los índices únicos que garantizan el talonario y un comprobante por
/// venta, el punto de venta único por terminal activa, los datos fiscales del emisor y el tratamiento de IVA.
/// </summary>
public class ComprobanteFiscalPersistenciaTests : PedidosPruebaBase
{
    private const string IndiceTalonario = "UX_COMPROBANTES_FISCALES_Talonario";
    private const string IndiceVenta = "UX_COMPROBANTES_FISCALES_id_venta";
    private const string IndicePuntoVentaTerminal = "UX_TERMINALES_punto_venta";

    private static readonly DateTime AhoraUtc = new(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);

    private int _idTurno;
    private int _secuenciaArticulos;

    public ComprobanteFiscalPersistenciaTests()
        : base("ComprobanteFiscal")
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
    public async Task Comprobante_ConsumidorFinalAnonimo_VuelveIgualDeLaBase()
    {
        // Arrange
        var idVenta = await SembrarVentaAsync();
        var comprobante = ComprobanteFiscal.Crear(
            idVenta, TipoComprobanteFiscalEnum.FacturaB, 3, ReceptorFiscal.ConsumidorFinalAnonimo(), 1500m);
        Contexto.ComprobantesFiscales.Add(comprobante);
        await Contexto.SaveChangesAsync();

        // Act
        await using var otraTerminal = NuevoContexto();
        var leido = await otraTerminal.ComprobantesFiscales.AsNoTracking().SingleAsync(c => c.Id == comprobante.Id);

        // Assert
        leido.IdVenta.Should().Be(idVenta);
        leido.TipoComprobante.Should().Be(TipoComprobanteFiscalEnum.FacturaB);
        leido.PuntoVenta.Should().Be(3);
        leido.ImporteTotal.Should().Be(1500m);
        leido.Estado.Should().Be(EstadoComprobanteFiscalEnum.PendienteDeEmision);
        leido.NumeroComprobante.Should().BeNull();
        leido.Cae.Should().BeNull();
        leido.Receptor.EsAnonimo.Should().BeTrue();
        leido.Receptor.NumeroDocumento.Should().BeNull();
        leido.Receptor.CondicionIva.Should().Be(CondicionIvaEnum.ConsumidorFinal);
    }

    [Fact]
    public async Task Comprobante_ConReceptorCuitReservadoYAutorizado_ConservaLaFotoYLasTransiciones()
    {
        // Arrange: Factura A a un Responsable Inscripto con CUIT
        var idVenta = await SembrarVentaAsync();
        var cliente = ClientesDePrueba.Crear();
        var comprobante = ComprobanteFiscal.Crear(
            idVenta, TipoComprobanteFiscalEnum.FacturaA, 2, ReceptorFiscal.Desde(cliente), 12100m);
        Contexto.ComprobantesFiscales.Add(comprobante);
        await Contexto.SaveChangesAsync();

        // Act: reserva del número (se persiste antes de pedir el CAE) y autorización
        comprobante.ReservarNumero(41, AhoraUtc);
        await Contexto.SaveChangesAsync();
        comprobante.Autorizar("74123456789012", new DateOnly(2026, 12, 8), new DateOnly(2026, 11, 28), AhoraUtc);
        await Contexto.SaveChangesAsync();

        // Assert
        await using var otraTerminal = NuevoContexto();
        var leido = await otraTerminal.ComprobantesFiscales.AsNoTracking().SingleAsync(c => c.Id == comprobante.Id);
        leido.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        leido.NumeroComprobante.Should().Be(41);
        leido.Cae.Should().Be("74123456789012");
        leido.FechaVtoCae.Should().Be(new DateOnly(2026, 12, 8));
        leido.FechaComprobante.Should().Be(new DateOnly(2026, 11, 28));
        leido.FechaAutorizacion.Should().Be(AhoraUtc);
        leido.CantidadIntentos.Should().Be(1);
        leido.FechaUltimoIntento.Should().Be(AhoraUtc);
        leido.Receptor.TipoDocumento.Should().Be(TipoDocumentoEnum.Cuit);
        leido.Receptor.NumeroDocumento.Should().Be(cliente.NumeroDocumento);
        leido.Receptor.CondicionIva.Should().Be(CondicionIvaEnum.ResponsableInscripto);
    }

    [Fact]
    public async Task Comprobante_ModificadoDesdeDosTerminales_LaSegundaEscrituraEsUnConflicto()
    {
        // Arrange
        var idVenta = await SembrarVentaAsync();
        var comprobante = ComprobanteFiscal.Crear(
            idVenta, TipoComprobanteFiscalEnum.FacturaB, 1, ReceptorFiscal.ConsumidorFinalAnonimo(), 500m);
        Contexto.ComprobantesFiscales.Add(comprobante);
        await Contexto.SaveChangesAsync();

        await using var otraTerminal = NuevoContexto();
        var copia = await otraTerminal.ComprobantesFiscales.SingleAsync(c => c.Id == comprobante.Id);

        comprobante.ReservarNumero(1, AhoraUtc);
        await Contexto.SaveChangesAsync();

        // Act: la otra terminal tenía la versión anterior (rowversion)
        copia.ReservarNumero(1, AhoraUtc);
        var act = () => new UnitOfWork(otraTerminal).SaveChangesAsync();

        // Assert
        await act.Should().ThrowAsync<ConflictoDeConcurrenciaException>();
    }

    [Fact]
    public async Task Talonario_DosComprobantesConElMismoPuntoTipoYNumero_LoRechazaElIndice()
    {
        // Arrange
        var primero = await SembrarComprobanteConNumeroAsync(puntoVenta: 1, numero: 10);
        primero.NumeroComprobante.Should().Be(10);

        var idVenta = await SembrarVentaAsync();
        var segundo = ComprobanteFiscal.Crear(
            idVenta, TipoComprobanteFiscalEnum.FacturaB, 1, ReceptorFiscal.ConsumidorFinalAnonimo(), 800m);
        Contexto.ComprobantesFiscales.Add(segundo);
        await Contexto.SaveChangesAsync();

        // Act
        segundo.ReservarNumero(10, AhoraUtc);
        var act = () => new UnitOfWork(Contexto).SaveChangesAsync();

        // Assert
        var excepcion = await act.Should().ThrowAsync<RestriccionDeUnicidadException>();
        excepcion.Which.CorrespondeAIndice(IndiceTalonario).Should().BeTrue();
    }

    [Fact]
    public async Task Talonario_MismoNumeroEnOtroPuntoDeVentaOEnOtroTipo_Conviven()
    {
        // Act
        await SembrarComprobanteConNumeroAsync(puntoVenta: 1, numero: 5);
        await SembrarComprobanteConNumeroAsync(puntoVenta: 2, numero: 5);
        await SembrarComprobanteConNumeroAsync(puntoVenta: 1, numero: 5, TipoComprobanteFiscalEnum.FacturaC);

        // Assert
        (await Contexto.ComprobantesFiscales.CountAsync(c => c.NumeroComprobante == 5)).Should().Be(3);
    }

    [Fact]
    public async Task Talonario_VariosComprobantesSinNumeroReservado_Conviven()
    {
        // Act: los que aún no reservaron número (NULL) no compiten por el índice filtrado
        for (var i = 0; i < 3; i++)
        {
            var idVenta = await SembrarVentaAsync();
            Contexto.ComprobantesFiscales.Add(ComprobanteFiscal.Crear(
                idVenta, TipoComprobanteFiscalEnum.FacturaB, 1, ReceptorFiscal.ConsumidorFinalAnonimo(), 100m));
        }

        await Contexto.SaveChangesAsync();

        // Assert
        (await Contexto.ComprobantesFiscales.CountAsync(c => c.NumeroComprobante == null)).Should().Be(3);
    }

    [Fact]
    public async Task Comprobante_SegundoComprobanteParaLaMismaVenta_LoRechazaElIndice()
    {
        // Arrange
        var idVenta = await SembrarVentaAsync();
        Contexto.ComprobantesFiscales.Add(ComprobanteFiscal.Crear(
            idVenta, TipoComprobanteFiscalEnum.FacturaB, 1, ReceptorFiscal.ConsumidorFinalAnonimo(), 100m));
        await Contexto.SaveChangesAsync();

        // Act: la emisión simultánea de la misma venta desde otra terminal (otro contexto)
        await using var otraTerminal = NuevoContexto();
        otraTerminal.ComprobantesFiscales.Add(ComprobanteFiscal.Crear(
            idVenta, TipoComprobanteFiscalEnum.FacturaB, 2, ReceptorFiscal.ConsumidorFinalAnonimo(), 100m));
        var act = () => new UnitOfWork(otraTerminal).SaveChangesAsync();

        // Assert
        var excepcion = await act.Should().ThrowAsync<RestriccionDeUnicidadException>();
        excepcion.Which.CorrespondeAIndice(IndiceVenta).Should().BeTrue();
    }

    [Fact]
    public async Task Comprobante_ConVentaInexistente_LoRechazaLaClaveForanea()
    {
        // Act
        Contexto.ComprobantesFiscales.Add(ComprobanteFiscal.Crear(
            999_999, TipoComprobanteFiscalEnum.FacturaB, 1, ReceptorFiscal.ConsumidorFinalAnonimo(), 100m));
        var act = () => Contexto.SaveChangesAsync();

        // Assert
        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task Terminal_DosActivasConElMismoPuntoDeVenta_LoRechazaElIndice()
    {
        // Arrange
        var primera = Terminal.Crear("Mostrador A", "EQUIPO-A");
        primera.AsignarPuntoVenta(4);
        Contexto.Terminales.Add(primera);
        await Contexto.SaveChangesAsync();

        // Act
        var segunda = Terminal.Crear("Mostrador B", "EQUIPO-B");
        segunda.AsignarPuntoVenta(4);
        Contexto.Terminales.Add(segunda);
        var act = () => new UnitOfWork(Contexto).SaveChangesAsync();

        // Assert
        var excepcion = await act.Should().ThrowAsync<RestriccionDeUnicidadException>();
        excepcion.Which.CorrespondeAIndice(IndicePuntoVentaTerminal).Should().BeTrue();
    }

    [Fact]
    public async Task Terminal_VariasSinPuntoDeVenta_Conviven()
    {
        // Act: el punto de venta es nulo hasta que el Gerente lo asigna
        Contexto.Terminales.Add(Terminal.Crear("Mostrador A", "EQUIPO-A"));
        Contexto.Terminales.Add(Terminal.Crear("Mostrador B", "EQUIPO-B"));
        await Contexto.SaveChangesAsync();

        // Assert
        (await Contexto.Terminales.CountAsync(t => t.PuntoVenta == null)).Should().BeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public async Task Terminal_DadaDeBajaLiberaSuPuntoDeVenta()
    {
        // Arrange
        var primera = Terminal.Crear("Mostrador A", "EQUIPO-A");
        primera.AsignarPuntoVenta(4);
        Contexto.Terminales.Add(primera);
        await Contexto.SaveChangesAsync();
        primera.MarkAsDeleted();
        await Contexto.SaveChangesAsync();

        // Act
        var segunda = Terminal.Crear("Mostrador B", "EQUIPO-B");
        segunda.AsignarPuntoVenta(4);
        Contexto.Terminales.Add(segunda);
        await Contexto.SaveChangesAsync();

        // Assert
        (await Contexto.Terminales.CountAsync(t => t.PuntoVenta == 4)).Should().Be(1);
    }

    [Fact]
    public async Task ConfiguracionComercial_Sembrada_EsResponsableInscriptoConElTopePorDefecto()
    {
        // Act
        var configuracion = await Contexto.ConfiguracionesComerciales.AsNoTracking().SingleAsync();

        // Assert
        configuracion.CondicionFiscalEmisor.Should().Be(CondicionFiscalEmisorEnum.ResponsableInscripto);
        configuracion.CuitEmisor.Should().BeNull();
        configuracion.TopeConsumidorFinalAnonimo.Should().Be(10_000_000m);
    }

    [Fact]
    public async Task ConfiguracionComercial_ConDatosFiscales_LosPersiste()
    {
        // Arrange
        var configuracion = await Contexto.ConfiguracionesComerciales.SingleAsync();
        configuracion.CambiarDatosFiscales(CondicionFiscalEmisorEnum.Monotributo, "20-12345678-6");
        configuracion.CambiarTopeConsumidorFinalAnonimo(5_000_000m);

        // Act
        await Contexto.SaveChangesAsync();

        // Assert
        await using var otraTerminal = NuevoContexto();
        var leida = await otraTerminal.ConfiguracionesComerciales.AsNoTracking().SingleAsync();
        leida.CondicionFiscalEmisor.Should().Be(CondicionFiscalEmisorEnum.Monotributo);
        leida.CuitEmisor.Should().Be("20123456786");
        leida.TopeConsumidorFinalAnonimo.Should().Be(5_000_000m);
    }

    [Fact]
    public async Task Articulo_ConTratamientoDeIva_LoPersiste()
    {
        // Arrange
        var articulo = NuevoArticulo();
        articulo.CambiarTratamientoIva(TratamientoIvaEnum.Gravado10_5);
        Contexto.Articulos.Add(articulo);
        var porDefecto = NuevoArticulo();
        Contexto.Articulos.Add(porDefecto);

        // Act
        await Contexto.SaveChangesAsync();

        // Assert
        await using var otraTerminal = NuevoContexto();
        (await otraTerminal.Articulos.AsNoTracking().SingleAsync(a => a.Id == articulo.Id))
            .TratamientoIva.Should().Be(TratamientoIvaEnum.Gravado10_5);
        (await otraTerminal.Articulos.AsNoTracking().SingleAsync(a => a.Id == porDefecto.Id))
            .TratamientoIva.Should().Be(TratamientoIvaEnum.Gravado21);
    }

    [Fact]
    public async Task DetalleVenta_ConTratamientoDeIva_LoPersiste()
    {
        // Arrange
        var articulo = NuevoArticulo();
        articulo.CambiarTratamientoIva(TratamientoIvaEnum.Exento);
        Contexto.Articulos.Add(articulo);
        await Contexto.SaveChangesAsync();

        var venta = Venta.Registrar(_idTurno, IdUsuario, null);
        venta.AgregarItem(articulo.Id, 1, articulo.PrecioVenta, articulo.CostoReposicion, articulo.TratamientoIva);
        venta.ImputarPago(MedioPagoEnum.Efectivo, venta.Total);
        Contexto.Ventas.Add(venta);

        // Act
        await Contexto.SaveChangesAsync();

        // Assert
        await using var otraTerminal = NuevoContexto();
        var leida = await otraTerminal.Ventas.AsNoTracking().Include(v => v.Detalles).SingleAsync(v => v.Id == venta.Id);
        leida.Detalles.Should().ContainSingle().Which.TratamientoIva.Should().Be(TratamientoIvaEnum.Exento);
    }

    [Fact]
    public async Task Comprobante_PuntoDeVentaFueraDeRango_LoRechazaElCheck()
    {
        // Arrange
        var idVenta = await SembrarVentaAsync();

        // Act: un script externo que salta el Dominio
        var act = () => Contexto.Database.ExecuteSqlRawAsync(
            "INSERT INTO COMPROBANTES_FISCALES (id_venta, tipo_comprobante, punto_venta, estado, importe_total, " +
            "cantidad_intentos, receptor_condicion_iva, created_at) " +
            "VALUES ({0}, 'FacturaB', 100000, 'PendienteDeEmision', 10, 0, 'ConsumidorFinal', SYSUTCDATETIME())",
            idVenta);

        // Assert
        await act.Should().ThrowAsync<Exception>().WithMessage("*CK_COMPROBANTES_FISCALES_Numeracion*");
    }

    private Articulo NuevoArticulo()
    {
        var numero = ++_secuenciaArticulos;
        return new Articulo
        {
            Descripcion = $"Artículo fiscal {numero}",
            CodigoBarras = $"779100000{numero:D4}",
            CostoReposicion = 100m,
            PorcentajeGanancia = 50m,
            PrecioVenta = 150m,
            StockActual = 100,
            StockMinimo = 1
        };
    }

    /// <summary>Registra una venta mínima (un renglón, pagada en efectivo) y devuelve su Id.</summary>
    private async Task<int> SembrarVentaAsync()
    {
        var articulo = NuevoArticulo();
        Contexto.Articulos.Add(articulo);
        await Contexto.SaveChangesAsync();

        var venta = Venta.Registrar(_idTurno, IdUsuario, null);
        venta.AgregarItem(articulo.Id, 1, articulo.PrecioVenta, articulo.CostoReposicion, articulo.TratamientoIva);
        venta.ImputarPago(MedioPagoEnum.Efectivo, venta.Total);
        Contexto.Ventas.Add(venta);
        await Contexto.SaveChangesAsync();
        return venta.Id;
    }

    private async Task<ComprobanteFiscal> SembrarComprobanteConNumeroAsync(
        int puntoVenta,
        int numero,
        TipoComprobanteFiscalEnum tipo = TipoComprobanteFiscalEnum.FacturaB)
    {
        var idVenta = await SembrarVentaAsync();
        var comprobante = ComprobanteFiscal.Crear(idVenta, tipo, puntoVenta, ReceptorFiscal.ConsumidorFinalAnonimo(), 150m);
        comprobante.ReservarNumero(numero, AhoraUtc);
        Contexto.ComprobantesFiscales.Add(comprobante);
        await Contexto.SaveChangesAsync();
        return comprobante;
    }
}
