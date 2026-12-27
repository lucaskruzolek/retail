using Retail.Application.Services;
using Retail.Domain.Entities;

namespace Retail.App.Services;

public enum AccionVigiaEnum
{
    Nada,
    CuentaRegresiva,
    Cerrar
}

/// <param name="Accion">Qué debe hacer la terminal ahora.</param>
/// <param name="Restante">Lo que falta para cerrarse; solo tiene sentido en la cuenta regresiva.</param>
public readonly record struct EstadoVigia(AccionVigiaEnum Accion, TimeSpan Restante);

/// <summary>
/// Decide cuándo esta terminal debe cerrarse por una actualización aprobada (AU-20). Solo mira el aviso que trae el latido:
/// un mantenimiento por otro motivo (una restauración) no cierra nada. No usa ventanas, así se prueba con un reloj falso.
/// </summary>
public sealed class VigiaActualizacion
{
    // La hora local se recalcula en cada latido con el reloj del servidor: puede variar un poco sin ser otro aviso.
    private static readonly TimeSpan ToleranciaDeReloj = TimeSpan.FromSeconds(5);

    private readonly IEstadoMantenimiento _estado;
    private readonly TimeProvider _reloj;
    private DateTime? _programado;
    private DateTime _cierre;

    public VigiaActualizacion(IEstadoMantenimiento estado, TimeProvider? reloj = null)
    {
        _estado = estado ?? throw new ArgumentNullException(nameof(estado));
        _reloj = reloj ?? TimeProvider.System;
    }

    public EstadoVigia Evaluar()
    {
        if (_estado.ProgramadoParaLocal is not { } programado || !RegistroActualizacion.EsMotivoDeActualizacion(_estado.Motivo))
        {
            _programado = null;
            return default;
        }

        var ahora = _reloj.GetLocalNow().DateTime;
        if (ahora - programado >= ParametrosActualizacion.VigenciaPara(_estado.Motivo))
        {
            // La tarea del servidor nunca llegó a aplicarla: cerrar no serviría y dejaría al Gerente sin poder cancelarla.
            return default;
        }

        if (RegistroActualizacion.EsMotivoEnCurso(_estado.Motivo))
        {
            // "Actualizar ahora", o el servidor ya empezó: no hay cuenta regresiva.
            return new EstadoVigia(AccionVigiaEnum.Cerrar, TimeSpan.Zero);
        }

        if (_programado is not { } anterior || (programado - anterior).Duration() > ToleranciaDeReloj)
        {
            // El latido corre cada minuto: si el aviso llegó sobre la hora, igual se da un mínimo para terminar.
            _programado = programado;
            var minimo = ahora + ParametrosActualizacion.AvisoMinimo;
            _cierre = programado > minimo ? programado : minimo;
        }

        var restante = _cierre - ahora;
        if (restante <= TimeSpan.Zero)
        {
            return new EstadoVigia(AccionVigiaEnum.Cerrar, TimeSpan.Zero);
        }

        return restante <= ParametrosActualizacion.CuentaRegresiva
            ? new EstadoVigia(AccionVigiaEnum.CuentaRegresiva, restante)
            : default;
    }
}
