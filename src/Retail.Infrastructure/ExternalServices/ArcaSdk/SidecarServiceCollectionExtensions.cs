using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Retail.Application.Interfaces.Infrastructure;

namespace Retail.Infrastructure.ExternalServices.ArcaSdk;

public static class SidecarServiceCollectionExtensions
{
    /// <summary>
    /// Registra el servicio que arranca y detiene el sidecar fiscal con la aplicación (FE-24). Solo lo llama
    /// <c>Retail.App</c>: <c>Retail.Cli</c> no necesita el sidecar. Requiere que <c>AddInfrastructure</c> haya
    /// registrado <see cref="IArcaClient"/>.
    /// </summary>
    public static IServiceCollection AddSidecarFiscal(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ArcaOptions>(configuration.GetSection(ArcaOptions.SectionName));
        services.TryAddSingleton<ILanzadorSidecar, LanzadorSidecarProceso>();
        services.AddSingleton<IHostedService>(serviceProvider => new ProcesoSidecarHostedService(
            serviceProvider.GetRequiredService<IArcaClient>(),
            serviceProvider.GetRequiredService<IOptions<ArcaOptions>>(),
            serviceProvider.GetRequiredService<ILanzadorSidecar>(),
            serviceProvider.GetRequiredService<ILogger<ProcesoSidecarHostedService>>()));
        return services;
    }
}
