using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Retail.Application;
using Xunit;

namespace Retail.Application.UnitTests;

public class DependencyInjectionTests
{
    [Fact]
    public void AddApplicationServices_DebeRetornarServiceCollectionValido()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        var result = services.AddApplicationServices();

        // Assert
        result.Should().BeSameAs(services);
        services.Should().Contain(d => d.ServiceType == typeof(Retail.Application.Interfaces.Services.IUsuarioService));
        services.Should().Contain(d => d.ServiceType == typeof(FluentValidation.IValidator<Retail.Application.DTOs.Usuarios.CrearUsuarioDto>));
    }

    [Fact]
    public void AddApplicationServices_RegistraElServicioDePresupuestosYSusValidadores()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddApplicationServices();

        // Assert: el resto de las dependencias (consulta, exportador, impresora) las aporta Infrastructure.
        services.Should().Contain(d => d.ServiceType == typeof(Retail.Application.Interfaces.Services.IPresupuestoService));
        services.Should().Contain(d => d.ServiceType == typeof(FluentValidation.IValidator<Retail.Application.DTOs.Presupuestos.CrearPresupuestoDto>));
        services.Should().Contain(d => d.ServiceType == typeof(FluentValidation.IValidator<Retail.Application.DTOs.Presupuestos.ConsultaPresupuestosDto>));
    }

    [Fact]
    public void AddApplicationServices_NoRegistraLasOperacionesPrivilegiadasDeAdministracion()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddApplicationServices();

        // Assert: la aplicación WPF no puede resolver las operaciones sin actor (migrar, primer Gerente).
        services.Should().Contain(d => d.ServiceType == typeof(Retail.Application.Interfaces.Services.IEstadoSistemaService));
        services.Should().NotContain(d => d.ServiceType == typeof(Retail.Application.Interfaces.Services.IAdministracionSistemaService));
    }

    [Fact]
    public void AddAdministracionSistema_RegistraLasOperacionesPrivilegiadas()
    {
        var services = new ServiceCollection();

        services.AddAdministracionSistema();

        services.Should().Contain(d => d.ServiceType == typeof(Retail.Application.Interfaces.Services.IAdministracionSistemaService));
    }

    [Fact]
    public void AddApplicationServices_RegistraElServicioDeActualizacionesPeroNoElAgente()
    {
        var services = new ServiceCollection();

        services.AddApplicationServices();

        services.Should().Contain(d => d.ServiceType == typeof(Retail.Application.Services.LectorManifiesto));
        services.Should().Contain(d => d.ServiceType == typeof(Retail.Application.Interfaces.Services.IActualizacionService));
        services.Should().NotContain(d => d.ServiceType == typeof(Retail.Application.Interfaces.Services.IAgenteActualizacion));
    }

    [Fact]
    public void AddAdministracionSistema_RegistraElAgenteDeActualizacion()
    {
        var services = new ServiceCollection();

        services.AddAdministracionSistema();

        services.Should().Contain(d => d.ServiceType == typeof(Retail.Application.Interfaces.Services.IAgenteActualizacion));
    }
}
