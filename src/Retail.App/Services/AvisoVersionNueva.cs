using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Retail.App.Navegacion;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;

namespace Retail.App.Services;

/// <summary>
/// Al abrir Retail, avisa al Gerente si hay una versión nueva y le ofrece ir a Ajustes, donde se aprueba (AU-9). Los demás
/// roles no pueden actualizar, así que no reciben el aviso.
/// </summary>
/// <remarks>Usa su propio scope de DI, que se descarta al terminar: el Shell es Singleton (H-19).</remarks>
public sealed class AvisoVersionNueva
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ICurrentUserSession _sesion;
    private readonly IActualizacionDialogService _dialogos;
    private readonly INavegacionSecciones _navegacion;
    private readonly ILogger<AvisoVersionNueva> _logger;

    public AvisoVersionNueva(
        IServiceScopeFactory scopeFactory,
        ICurrentUserSession sesion,
        IActualizacionDialogService dialogos,
        INavegacionSecciones navegacion,
        ILogger<AvisoVersionNueva> logger)
    {
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _sesion = sesion ?? throw new ArgumentNullException(nameof(sesion));
        _dialogos = dialogos ?? throw new ArgumentNullException(nameof(dialogos));
        _navegacion = navegacion ?? throw new ArgumentNullException(nameof(navegacion));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Se llama en el hilo de la UI; la consulta corre fuera de él. Nunca lanza.</summary>
    public async Task MostrarSiHayAsync()
    {
        if (!_sesion.EsGerente || await Task.Run(BuscarAsync) is not { } version)
        {
            return;
        }

        var irAAjustes = _dialogos.Confirmar(
            "Hay una actualización de Retail",
            $"Está disponible la versión {version}. Para instalarla, vaya a Ajustes → Actualizaciones." +
            $"{Environment.NewLine}{Environment.NewLine}¿Desea ir a Ajustes ahora?");
        if (irAAjustes)
        {
            _navegacion.IrA(RegistroNavegacion.Ajustes.Paginas[0].Id);
        }
    }

    private async Task<string?> BuscarAsync()
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var actualizaciones = scope.ServiceProvider.GetRequiredService<IActualizacionService>();
            if (await actualizaciones.ConsultarAsync() is not { HayVersionNueva: true } disponible)
            {
                return null;
            }

            // Si ya la aprobó para esta noche, no hay nada que decidir.
            var ultimas = await actualizaciones.ListarAsync(1);
            return ultimas is [{ Estado: EstadoActualizacionEnum.Aprobada }, ..] ? null : disponible.VersionDisponible;
        }
        catch (Exception ex)
        {
            // Sin internet se trabaja igual: queda en el log.
            _logger.LogWarning(ex, "No se pudo consultar si hay una versión nueva al abrir");
            return null;
        }
    }
}
