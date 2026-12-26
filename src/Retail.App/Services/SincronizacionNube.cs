using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Retail.Application.DTOs.Nube;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Services;

namespace Retail.App.Services;

/// <summary>
/// Implementación de <see cref="ISincronizacionNube"/>. Es Singleton y abre un scope por importación: nunca comparte el
/// DbContext de una pantalla (H-19) y sigue aunque el usuario navegue a otra.
/// </summary>
public sealed class SincronizacionNube : ISincronizacionNube
{
    private readonly object _sincronizacion = new();
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ICurrentUserSession _sesion;
    private readonly IAvisoFlotanteService _avisos;
    private readonly ILogger<SincronizacionNube> _logger;
    private readonly Lazy<bool> _configurada;
    private Task<EstadoSincronizacionNubeEnum>? _enCurso;

    public SincronizacionNube(
        IServiceScopeFactory scopeFactory,
        ICurrentUserSession sesion,
        IAvisoFlotanteService avisos,
        ILogger<SincronizacionNube> logger)
    {
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _sesion = sesion ?? throw new ArgumentNullException(nameof(sesion));
        _avisos = avisos ?? throw new ArgumentNullException(nameof(avisos));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _configurada = new Lazy<bool>(() =>
        {
            using var scope = _scopeFactory.CreateScope();
            return scope.ServiceProvider.GetRequiredService<IBandejaNube>().EstaConfigurada;
        });
    }

    public bool EstaConfigurada => _configurada.Value;

    public async Task<EstadoSincronizacionNubeEnum> SincronizarAsync(bool avisarSinConexion = false)
    {
        if (!EstaConfigurada || _sesion.IdUsuario is not int idUsuario)
        {
            return EstadoSincronizacionNubeEnum.NoConfigurada;
        }

        Task<EstadoSincronizacionNubeEnum> importacion;
        lock (_sincronizacion)
        {
            if (_enCurso is null || _enCurso.IsCompleted)
            {
                // Ley 4: la red y la base fuera del hilo de UI.
                _enCurso = Task.Run(() => ImportarAsync(idUsuario));
            }

            importacion = _enCurso;
        }

        var estado = await importacion;
        if (avisarSinConexion && estado == EstadoSincronizacionNubeEnum.SinConexion)
        {
            _avisos.Mostrar("No se pudo consultar la nube. Se muestra lo que ya está en Retail.", TipoAvisoFlotanteEnum.Advertencia);
        }

        return estado;
    }

    private async Task<EstadoSincronizacionNubeEnum> ImportarAsync(int idUsuario)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var resultado = await scope.ServiceProvider.GetRequiredService<IImportacionNubeService>().ImportarAsync(idUsuario);
            Informar(resultado);
            return resultado.HayNovedades ? EstadoSincronizacionNubeEnum.ConNovedades : EstadoSincronizacionNubeEnum.SinNovedades;
        }
        catch (NubeNoDisponibleException ex)
        {
            _logger.LogWarning(ex, "No se pudieron traer las listas y los presupuestos de la nube");
            return EstadoSincronizacionNubeEnum.SinConexion;
        }
        catch (Exception ex)
        {
            // Corre en segundo plano: un error inesperado se registra, pero no debe interrumpir una venta.
            _logger.LogError(ex, "Error al importar de la nube");
            return EstadoSincronizacionNubeEnum.SinConexion;
        }
    }

    private void Informar(ResultadoImportacionNubeDto resultado)
    {
        foreach (var fallo in resultado.Fallidos)
        {
            _logger.LogError(fallo.Causa, "{Pendiente} no se pudo importar de la nube; se reintentará", fallo.Pendiente);
        }

        foreach (var rechazo in resultado.Rechazos)
        {
            _logger.LogWarning("Pendiente de la nube rechazado: {Motivo}", rechazo);
            _avisos.Mostrar(rechazo, TipoAvisoFlotanteEnum.Advertencia);
        }

        if (resultado.HayNovedades)
        {
            _avisos.Mostrar(DescribirNovedades(resultado), TipoAvisoFlotanteEnum.Exito);
        }
    }

    private static string DescribirNovedades(ResultadoImportacionNubeDto resultado)
    {
        var partes = new List<string>();
        if (resultado.ListasImportadas > 0)
        {
            partes.Add(resultado.ListasImportadas == 1 ? "1 lista" : $"{resultado.ListasImportadas} listas");
        }

        if (resultado.PresupuestosImportados > 0)
        {
            partes.Add(resultado.PresupuestosImportados == 1 ? "1 presupuesto" : $"{resultado.PresupuestosImportados} presupuestos");
        }

        return $"Llegó de la nube: {string.Join(" y ", partes)}.";
    }
}
