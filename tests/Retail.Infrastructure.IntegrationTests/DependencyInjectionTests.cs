using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Retail.Application;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Infrastructure.ExternalServices.ArcaSdk;
using Retail.Infrastructure.Facturas;
using Retail.Infrastructure.Hardware;
using Retail.Infrastructure.Listas;
using Retail.Infrastructure.Persistence.Services;
using Retail.Infrastructure.Presupuestos;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests;

public class DependencyInjectionTests
{
    [Fact]
    public void AddInfrastructureServices_DebeRetornarServiceCollectionValido()
    {
        // Arrange
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        // Act
        var result = services.AddInfrastructureServices(configuration);

        // Assert
        result.Should().BeSameAs(services);
    }

    [Fact]
    public void AddInfrastructureServices_ConUseMockArcaTrue_RegistraMockArcaClientYPrinterService()
    {
        // Arrange
        var inMemorySettings = new Dictionary<string, string?>
        {
            ["ArcaSettings:UseMockArca"] = "true",
            ["ArcaSettings:BaseUrl"] = "http://localhost:8080",
            ["ArcaSettings:TimeoutSeconds"] = "10",
            ["TicketPrinterSettings:OutputDirectory"] = "test-tickets"
        };

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(inMemorySettings)
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();

        // Act
        services.AddInfrastructureServices(configuration);
        var provider = services.BuildServiceProvider();

        // Assert
        var printerService = provider.GetService<ITicketPrinterService>();
        printerService.Should().NotBeNull();
        printerService.Should().BeOfType<FileDebugTicketPrinterService>();

        var arcaClient = provider.GetService<IArcaClient>();
        arcaClient.Should().NotBeNull();
        arcaClient.Should().BeOfType<MockArcaClient>();
        provider.GetService<IArcaClient>().Should().BeSameAs(arcaClient, "el mock es el ARCA de la sesión: un Singleton (FE-26)");
    }

    [Fact]
    public void AddInfrastructureServices_ConUseMockArcaFalse_RegistraArcaClientReal()
    {
        // Arrange
        var inMemorySettings = new Dictionary<string, string?>
        {
            ["ArcaSettings:UseMockArca"] = "false",
            ["ArcaSettings:BaseUrl"] = "http://127.0.0.1:8085",
            ["ArcaSettings:TimeoutSeconds"] = "10"
        };

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(inMemorySettings)
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();

        // Act
        services.AddInfrastructureServices(configuration);
        var provider = services.BuildServiceProvider();

        // Assert
        var arcaClient = provider.GetService<IArcaClient>();
        arcaClient.Should().NotBeNull();
        arcaClient.Should().BeOfType<ArcaClient>();
    }

    [Fact]
    public void AddSidecarFiscal_ConUseMockArcaFalse_ResuelveSupervisorYServicioSinCiclo()
    {
        // Arrange
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ArcaSettings:UseMockArca"] = "false",
                ["ArcaSettings:BaseUrl"] = "http://127.0.0.1:8085"
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructureServices(configuration);
        services.AddSidecarFiscal(configuration);
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = false, ValidateScopes = true });

        // Act
        var supervisor = provider.GetService<ISupervisorSidecar>();
        var arcaClient = provider.GetService<IArcaClient>();
        var servicios = provider.GetServices<IHostedService>().ToList();

        // Assert
        supervisor.Should().NotBeNull().And.BeSameAs(provider.GetService<ISupervisorSidecar>(), "la señal es un Singleton");
        arcaClient.Should().BeOfType<ArcaClient>();
        servicios.Should().ContainSingle(servicio => servicio.GetType().Name == "ProcesoSidecarHostedService");
    }

    [Fact]
    public void AddInfrastructureServices_RegistraPersistenciaYSeguridadCorrectamente()
    {
        // Arrange
        var inMemorySettings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = ServidorDePruebas.CadenaDeConexion("RetailDb_DiTest"),
            ["ArcaSettings:UseMockArca"] = "true"
        };

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(inMemorySettings)
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();

        // Act
        services.AddInfrastructureServices(configuration);
        var provider = services.BuildServiceProvider();

        // Assert
        provider.GetService<Retail.Application.Interfaces.Infrastructure.IPasswordHasher>().Should().NotBeNull();
        provider.GetService<Retail.Infrastructure.Persistence.Context.RetailDbContext>().Should().NotBeNull();
        provider.GetService<Retail.Application.Interfaces.Persistence.IRetailDbContext>().Should().NotBeNull();
        provider.GetService<Retail.Application.Interfaces.Persistence.IUnitOfWork>().Should().NotBeNull();
        provider.GetService<Retail.Application.Interfaces.Persistence.IRepository<Retail.Domain.Entities.Articulo>>().Should().NotBeNull();
        provider.GetService<Retail.Application.Interfaces.Persistence.IRepository<Retail.Domain.Entities.ComprobanteFiscal>>().Should().NotBeNull();
    }

    [Fact]
    public void AddInfrastructureServices_ConAplicacion_ResuelveVentaYPresupuestoConElContenedorReal()
    {
        // Arrange: el contenedor real con Aplicación e Infraestructura; ValidateOnBuild detecta dependencias sin registrar
        var configuracion = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = ServidorDePruebas.CadenaDeConexion("RetailDb_DiTest"),
                ["ArcaSettings:UseMockArca"] = "true"
            })
            .Build();

        var servicios = new ServiceCollection();
        servicios.AddLogging();
        servicios.AddApplicationServices();
        servicios.AddInfrastructureServices(configuracion);
        using var proveedor = servicios.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var alcance = proveedor.CreateScope();

        // Act
        var presupuestos = alcance.ServiceProvider.GetService<IPresupuestoService>();
        var ventas = alcance.ServiceProvider.GetService<IVentaService>();
        var listas = alcance.ServiceProvider.GetService<IListaService>();

        // Assert
        presupuestos.Should().NotBeNull();
        ventas.Should().NotBeNull();
        listas.Should().NotBeNull();
        alcance.ServiceProvider.GetService<IPresupuestoQueryService>().Should().BeOfType<PresupuestoQueryService>();
        proveedor.GetService<IExportadorPresupuestoPdf>().Should().BeOfType<ExportadorPresupuestoPdf>();
        alcance.ServiceProvider.GetService<IListaQueryService>().Should().BeOfType<ListaQueryService>();
        proveedor.GetService<IExportadorListaPdf>().Should().BeOfType<ExportadorListaPdf>();
        proveedor.GetService<IExportadorMonotributoPdf>().Should().BeOfType<Retail.Infrastructure.Monotributo.ExportadorMonotributoPdf>();
        alcance.ServiceProvider.GetService<IComprobanteFiscalQueryService>().Should().BeOfType<ComprobanteFiscalQueryService>();
        alcance.ServiceProvider.GetService<IVentaQueryService>().Should().BeOfType<VentaQueryService>();
        alcance.ServiceProvider.GetService<IVentaConsultaService>().Should().NotBeNull();
        proveedor.GetService<IExportadorFacturaPdf>().Should().BeOfType<ExportadorFacturaPdf>();
    }
}
