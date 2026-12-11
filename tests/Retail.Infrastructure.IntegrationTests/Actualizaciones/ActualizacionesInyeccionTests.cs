using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Retail.Application.DTOs.Actualizaciones;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Infrastructure.Actualizaciones;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Actualizaciones;

/// <summary>
/// Registro de los servicios de actualización en el contenedor real (Track 6.8).
/// </summary>
public class ActualizacionesInyeccionTests
{
    [Fact]
    public void AddInfrastructureServices_ConUrlBase_ResuelveLosPuertosYLaPoliticaHabilitada()
    {
        using var proveedor = Construir(new Dictionary<string, string?>
        {
            ["Actualizaciones:UrlBase"] = "https://actualizaciones.ejemplo.test",
            ["Actualizaciones:Canal"] = "piloto"
        });

        proveedor.GetRequiredService<IFuenteActualizaciones>().Should().BeOfType<FuenteActualizacionesR2>();
        proveedor.GetRequiredService<IVerificadorFirma>().Should().BeOfType<VerificadorFirmaEcdsa>();
        proveedor.GetRequiredService<IInstaladorVersiones>().Should().BeOfType<InstaladorVersiones>();
        proveedor.GetRequiredService<IInstaladorVersiones>().Should().BeSameAs(proveedor.GetRequiredService<IInstaladorVersiones>());

        var politica = proveedor.GetRequiredService<PoliticaActualizaciones>();
        politica.Habilitada.Should().BeTrue();
        politica.Canal.Should().Be("piloto");
        politica.VersionAplicacion.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void AddInfrastructureServices_SinUrlBase_LaPoliticaQuedaDeshabilitadaYLaFuenteIgualResuelve()
    {
        using var proveedor = Construir([]);

        var politica = proveedor.GetRequiredService<PoliticaActualizaciones>();
        politica.Habilitada.Should().BeFalse();
        politica.Canal.Should().Be("estable");
        proveedor.GetRequiredService<IFuenteActualizaciones>().Should().NotBeNull();
    }

    [Fact]
    public void AddInfrastructureServices_ConUrlBase_ElClienteDeLaFuenteEnviaUserAgentDelActualizador()
    {
        using var proveedor = Construir(new Dictionary<string, string?>
        {
            ["Actualizaciones:UrlBase"] = "https://actualizaciones.ejemplo.test"
        });

        // El nombre del cliente con nombre de un cliente tipado es el nombre del tipo de servicio registrado.
        using var cliente = proveedor.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(IFuenteActualizaciones));

        cliente.DefaultRequestHeaders.UserAgent.Should().ContainSingle();
        var producto = cliente.DefaultRequestHeaders.UserAgent.Single();
        producto.Product!.Name.Should().Be("Retail-Actualizador");
        producto.Product.Version.Should().NotBeNullOrWhiteSpace();
    }

    private static ServiceProvider Construir(Dictionary<string, string?> valores)
    {
        valores["ConnectionStrings:DefaultConnection"] = ServidorDePruebas.CadenaDeConexion("RetailDb_DiTest");
        var configuracion = new ConfigurationBuilder().AddInMemoryCollection(valores).Build();

        var servicios = new ServiceCollection();
        servicios.AddLogging();
        servicios.AddInfrastructureServices(configuracion);
        return servicios.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = false });
    }
}
