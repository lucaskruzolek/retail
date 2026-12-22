using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.Services;
using Retail.Application.Validators.Fiscal;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Infrastructure.Persistence.Context;
using Retail.Infrastructure.Persistence.Repositories;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests;

/// <summary>
/// Configuración comercial global (D-38) contra SQL Server Express: la migración siembra la fila única, el servicio la
/// cambia y la persiste, y el CHECK rechaza una política que el Dominio no conoce.
/// </summary>
public class ConfiguracionComercialPersistenciaTests : IAsyncLifetime, IDisposable
{
    private readonly string _dbName = $"RetailDb_Test_ConfigCom_{Guid.NewGuid():N}";
    private RetailDbContext _context = null!;

    public async Task InitializeAsync()
    {
        _context = CrearContexto();
        await _context.Database.CrearDesdePlantillaAsync();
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

    private RetailDbContext CrearContexto()
    {
        var options = new DbContextOptionsBuilder<RetailDbContext>()
            .UseSqlServer(ServidorDePruebas.CadenaDeConexion(_dbName))
            .Options;

        return new RetailDbContext(options);
    }

    [Fact]
    public async Task Migracion_SiembraLaFilaUnicaConEnteroMasCercano()
    {
        // Act
        var filas = await _context.ConfiguracionesComerciales.AsNoTracking().ToListAsync();

        // Assert
        filas.Should().ContainSingle();
        filas[0].Id.Should().Be(ConfiguracionComercial.IdUnico);
        filas[0].RedondeoPrecio.Should().Be(RedondeoPrecioEnum.EnteroMasCercano);
    }

    [Fact]
    public async Task CambiarRedondeoPrecioAsync_PorUnGerente_LoPersisteYOtroContextoLoLee()
    {
        // Arrange
        var gerente = Usuario.Crear("gerente.config", "Ana", "López", "hash", RolUsuarioEnum.Gerente, "ana@libreria.com");
        _context.Usuarios.Add(gerente);
        await _context.SaveChangesAsync();

        var servicio = new ConfiguracionComercialService(
            new Repository<ConfiguracionComercial>(_context),
            new Repository<Usuario>(_context),
            new Repository<ComprobanteFiscal>(_context),
            new UnitOfWork(_context),
            new CambiarDatosFiscalesValidator(TimeProvider.System),
            new Retail.Application.Validators.Monotributo.PerfilMonotributoDtoValidator(),
            TimeProvider.System);

        // Act
        await servicio.CambiarRedondeoPrecioAsync(gerente.Id, RedondeoPrecioEnum.MultiploDe10Superior);

        // Assert: otra terminal (otro contexto) ve la política nueva
        await using var otraTerminal = CrearContexto();
        var servicioDeOtraTerminal = new ConfiguracionComercialService(
            new Repository<ConfiguracionComercial>(otraTerminal),
            new Repository<Usuario>(otraTerminal),
            new Repository<ComprobanteFiscal>(otraTerminal),
            new UnitOfWork(otraTerminal),
            new CambiarDatosFiscalesValidator(TimeProvider.System),
            new Retail.Application.Validators.Monotributo.PerfilMonotributoDtoValidator(),
            TimeProvider.System);
        var leida = await servicioDeOtraTerminal.ObtenerRedondeoPrecioAsync();
        leida.Should().Be(RedondeoPrecioEnum.MultiploDe10Superior);
    }

    // El CHECK de la base debe admitir toda política que conoce el Dominio.
    [Fact]
    public async Task RedondeoPrecio_CadaPoliticaDelDominio_LaAceptaElCheck()
    {
        foreach (var politica in Enum.GetValues<RedondeoPrecioEnum>())
        {
            var nombre = politica.ToString();

            var filas = await _context.Database.ExecuteSqlAsync(
                $"UPDATE CONFIGURACION_COMERCIAL SET redondeo_precio = {nombre} WHERE id_configuracion_comercial = 1");

            filas.Should().Be(1, "el CHECK debe admitir {0}", nombre);
        }
    }

    [Fact]
    public async Task RedondeoPrecio_ValorDesconocido_LoRechazaElCheck()
    {
        // Act: un script externo que salta el Dominio
        var accion = () => _context.Database.ExecuteSqlRawAsync(
            "UPDATE CONFIGURACION_COMERCIAL SET redondeo_precio = 'MultiploDe3' WHERE id_configuracion_comercial = 1");

        // Assert
        (await accion.Should().ThrowAsync<Microsoft.Data.SqlClient.SqlException>())
            .Which.Message.Should().Contain("CK_CONFIGURACION_COMERCIAL_RedondeoPrecio");
    }

    // ---------- Markup predeterminado ----------

    private static ConfiguracionComercialService CrearServicio(RetailDbContext contexto)
    {
        return new ConfiguracionComercialService(
            new Repository<ConfiguracionComercial>(contexto),
            new Repository<Usuario>(contexto),
            new Repository<ComprobanteFiscal>(contexto),
            new UnitOfWork(contexto),
            new CambiarDatosFiscalesValidator(TimeProvider.System),
            new Retail.Application.Validators.Monotributo.PerfilMonotributoDtoValidator(),
            TimeProvider.System);
    }

    [Fact]
    public async Task Migracion_LaFilaSembradaQuedaConElMarkupDeFabrica()
    {
        var fila = await _context.ConfiguracionesComerciales.AsNoTracking().SingleAsync();

        fila.PorcentajeGananciaPredeterminado.Should().Be(ConfiguracionComercial.PorcentajeGananciaPredeterminadoDeFabrica);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(32.5)]
    [InlineData(1000)]
    public async Task CambiarPorcentajeGananciaPredeterminadoAsync_PorUnGerente_LoPersisteIncluidoCeroYOtroContextoLoLee(double porcentaje)
    {
        // Arrange: el cero es el caso delicado, porque EF toma el valor CLR por defecto como "sin asignar" salvo que el
        // centinela de la columna sea otro.
        var gerente = Usuario.Crear("gerente.markup", "Ana", "López", "hash", RolUsuarioEnum.Gerente, "ana.markup@libreria.com");
        _context.Usuarios.Add(gerente);
        await _context.SaveChangesAsync();

        // Act
        await CrearServicio(_context).CambiarPorcentajeGananciaPredeterminadoAsync(gerente.Id, (decimal)porcentaje);

        // Assert
        await using var otraTerminal = CrearContexto();
        var leido = await CrearServicio(otraTerminal).ObtenerPorcentajeGananciaPredeterminadoAsync();
        leido.Should().Be((decimal)porcentaje);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1000.01)]
    public async Task PorcentajeGananciaPredeterminado_FueraDeRango_LoRechazaElCheck(double porcentaje)
    {
        // Act: un script externo que salta el Dominio
        var valor = (decimal)porcentaje;
        var accion = () => _context.Database.ExecuteSqlAsync(
            $"UPDATE CONFIGURACION_COMERCIAL SET porcentaje_ganancia_predeterminado = {valor} WHERE id_configuracion_comercial = 1");

        // Assert
        (await accion.Should().ThrowAsync<Microsoft.Data.SqlClient.SqlException>())
            .Which.Message.Should().Contain("CK_CONFIGURACION_COMERCIAL_PorcentajeGananciaPredeterminado");
    }

    [Fact]
    public async Task PorcentajeGananciaDelArticulo_ConPrecioFijadoAMano_ConservaCuatroDecimales()
    {
        // Arrange: 1003 sobre un costo de 833 deriva un markup de 20,4...% que la columna debe guardar sin recortar a 2
        // decimales, para que un recálculo posterior por cambio de costo no se desvíe del precio elegido.
        var articulo = new Articulo
        {
            Descripcion = "Cuaderno",
            CostoReposicion = 833m,
            PorcentajeGanancia = 40m,
            PrecioVenta = 1166m,
            StockMinimo = 5
        };
        articulo.FijarPrecioVenta(1003m);
        _context.Articulos.Add(articulo);
        await _context.SaveChangesAsync();

        // Act
        await using var otraTerminal = CrearContexto();
        var leido = await otraTerminal.Articulos.AsNoTracking().SingleAsync(a => a.Id == articulo.Id);

        // Assert
        leido.PrecioVenta.Should().Be(1003m);
        leido.PorcentajeGanancia.Should().Be(Math.Round(Articulo.CalcularPorcentajeGanancia(833m, 1003m), 4));
        leido.PorcentajeGanancia.Should().NotBe(Math.Round(leido.PorcentajeGanancia, 2));
    }

    [Fact]
    public async Task Migracion_LaFilaSembradaQuedaConSiempreFacturarYSinDatosDelEmisor()
    {
        // Act
        var fila = await _context.ConfiguracionesComerciales.AsNoTracking().SingleAsync();

        // Assert: comercios que ya existían (Módulo 5.5, VF-02, VF-15)
        fila.PoliticaFacturacion.Should().Be(PoliticaFacturacionEnum.SiempreFacturar);
        fila.RazonSocialEmisor.Should().BeNull();
        fila.DomicilioComercialEmisor.Should().BeNull();
        fila.IngresosBrutosEmisor.Should().BeNull();
        fila.InicioActividadesEmisor.Should().BeNull();
        fila.TieneDatosEmisorCompletos.Should().BeFalse();
    }

    [Fact]
    public async Task CambiarDatosFiscalesAsync_PoliticaYDatosDelEmisor_SePersistenYOtroContextoLosLee()
    {
        // Arrange
        var gerente = Usuario.Crear("gerente.emisor", "Ana", "López", "hash", RolUsuarioEnum.Gerente, "ana.emisor@libreria.com");
        _context.Usuarios.Add(gerente);
        await _context.SaveChangesAsync();

        var servicio = new ConfiguracionComercialService(
            new Repository<ConfiguracionComercial>(_context),
            new Repository<Usuario>(_context),
            new Repository<ComprobanteFiscal>(_context),
            new UnitOfWork(_context),
            new CambiarDatosFiscalesValidator(TimeProvider.System),
            new Retail.Application.Validators.Monotributo.PerfilMonotributoDtoValidator(),
            TimeProvider.System);

        // Act
        await servicio.CambiarDatosFiscalesAsync(
            gerente.Id,
            new CambiarDatosFiscalesDto
            {
                CondicionFiscalEmisor = CondicionFiscalEmisorEnum.ResponsableInscripto,
                CuitEmisor = "20123456786",
                TopeConsumidorFinalAnonimo = 5_000_000m,
                PoliticaFacturacion = PoliticaFacturacionEnum.SegunMedioDePago,
                RazonSocialEmisor = new string('R', ConfiguracionComercial.LongitudMaximaRazonSocialEmisor),
                DomicilioComercialEmisor = new string('D', ConfiguracionComercial.LongitudMaximaDomicilioComercialEmisor),
                IngresosBrutosEmisor = new string('1', ConfiguracionComercial.LongitudMaximaIngresosBrutosEmisor),
                InicioActividadesEmisor = new DateOnly(2018, 3, 1)
            });

        // Assert: otra terminal (otro contexto) ve todo, con los largos máximos de las columnas
        await using var otraTerminal = CrearContexto();
        var fila = await otraTerminal.ConfiguracionesComerciales.AsNoTracking().SingleAsync();
        fila.PoliticaFacturacion.Should().Be(PoliticaFacturacionEnum.SegunMedioDePago);
        fila.RazonSocialEmisor.Should().HaveLength(150);
        fila.DomicilioComercialEmisor.Should().HaveLength(200);
        fila.IngresosBrutosEmisor.Should().HaveLength(20);
        fila.InicioActividadesEmisor.Should().Be(new DateOnly(2018, 3, 1));
        fila.TieneDatosEmisorCompletos.Should().BeTrue();
    }
}
