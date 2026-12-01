using System.Collections.ObjectModel;

namespace Retail.App.Services;

/// <summary>
/// Implementación de <see cref="IAvisoFlotanteService"/>. Es <c>Singleton</c>: <c>NavigationService</c> crea un scope de DI por
/// pantalla y lo descarta al navegar, y un aviso debe sobrevivir al cambio de página (por ejemplo, al volver al POS después de
/// guardar). La colección solo se modifica en el hilo de la UI, el mismo desde el que la lee la vista.
/// </summary>
public sealed class AvisoFlotanteService : IAvisoFlotanteService, IDisposable
{
    /// <summary>Tope de avisos visibles; al llegar uno más se descarta el más viejo.</summary>
    public const int MaximoVisibles = 3;

    /// <summary>Tiempo en pantalla de un aviso de éxito o informativo.</summary>
    public static readonly TimeSpan DuracionNormal = TimeSpan.FromSeconds(5);

    /// <summary>Tiempo en pantalla de una advertencia: suele ser un texto más largo y pide leerlo con calma.</summary>
    public static readonly TimeSpan DuracionAdvertencia = TimeSpan.FromSeconds(12);

    private readonly ObservableCollection<AvisoFlotante> _activos = new();
    private readonly Dictionary<AvisoFlotante, ITimer> _temporizadores = new();
    private readonly TimeProvider _reloj;
    private readonly Action<Action> _enHiloDeUi;

    /// <param name="reloj">Fuente del tiempo; las pruebas inyectan un reloj controlable en lugar de esperar de verdad.</param>
    /// <param name="enHiloDeUi">
    /// Ejecuta una acción en el hilo de la UI. Sin él se usa el Dispatcher de la aplicación; si no hay aplicación WPF
    /// (pruebas), la acción corre en el acto.
    /// </param>
    public AvisoFlotanteService(TimeProvider? reloj = null, Action<Action>? enHiloDeUi = null)
    {
        _reloj = reloj ?? TimeProvider.System;
        _enHiloDeUi = enHiloDeUi ?? EjecutarEnDispatcher;
        Activos = new ReadOnlyObservableCollection<AvisoFlotante>(_activos);
    }

    public ReadOnlyObservableCollection<AvisoFlotante> Activos { get; }

    /// <summary>Duración predeterminada de cada tipo de aviso.</summary>
    public static TimeSpan DuracionPorDefecto(TipoAvisoFlotanteEnum tipo)
    {
        return tipo == TipoAvisoFlotanteEnum.Advertencia ? DuracionAdvertencia : DuracionNormal;
    }

    public void Mostrar(string texto, TipoAvisoFlotanteEnum tipo = TipoAvisoFlotanteEnum.Informacion, TimeSpan? duracion = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(texto);

        var espera = duracion ?? DuracionPorDefecto(tipo);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(espera, TimeSpan.Zero);

        var aviso = new AvisoFlotante(texto.Trim(), tipo);
        _enHiloDeUi(() => Agregar(aviso, espera));
    }

    public void Cerrar(AvisoFlotante aviso)
    {
        ArgumentNullException.ThrowIfNull(aviso);
        _enHiloDeUi(() => Quitar(aviso));
    }

    public void Dispose()
    {
        foreach (var temporizador in _temporizadores.Values)
        {
            temporizador.Dispose();
        }

        _temporizadores.Clear();
    }

    private void Agregar(AvisoFlotante aviso, TimeSpan espera)
    {
        while (_activos.Count >= MaximoVisibles)
        {
            Quitar(_activos[0]);
        }

        _activos.Add(aviso);

        // El temporizador llama desde un hilo del pool: la baja vuelve al hilo de la UI antes de tocar la colección.
        _temporizadores[aviso] = _reloj.CreateTimer(
            _ => Cerrar(aviso),
            state: null,
            dueTime: espera,
            period: Timeout.InfiniteTimeSpan);
    }

    private void Quitar(AvisoFlotante aviso)
    {
        if (!_activos.Remove(aviso))
        {
            return;
        }

        if (_temporizadores.Remove(aviso, out var temporizador))
        {
            temporizador.Dispose();
        }
    }

    private static void EjecutarEnDispatcher(Action accion)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            accion();
            return;
        }

        dispatcher.BeginInvoke(accion);
    }
}
