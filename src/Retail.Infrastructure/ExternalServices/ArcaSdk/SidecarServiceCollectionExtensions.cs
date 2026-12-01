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

        // FE-42: la señal es una pieza aparte que comparten ArcaClient (la dispara) y el supervisor (la escucha).
        // Así ArcaClient no depende del servicio hospedado, que a su vez depende de IArcaClient: sin ciclo.
        services.TryAddSingleton<SenalSupervisionSidecar>();
        services.TryAddSingleton<ISupervisorSidecar>(serviceProvider => serviceProvider.GetRequiredService<SenalSupervisionSidecar>());

        services.AddSingleton<IHostedService>(serviceProvider => new ProcesoSidecarHostedService(
            serviceProvider.GetRequiredService<IArcaClient>(),
            serviceProvider.GetRequiredService<IOptions<ArcaOptions>>(),
            serviceProvider.GetRequiredService<ILanzadorSidecar>(),
            serviceProvider.GetRequiredService<ILogger<ProcesoSidecarHostedService>>(),
            senal: serviceProvider.GetRequiredService<SenalSupervisionSidecar>()));
        return services;
    }
}
