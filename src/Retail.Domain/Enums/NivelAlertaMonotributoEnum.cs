namespace Retail.Domain.Enums;

/// <summary>
/// Nivel de alerta del monitor del monotributo (Módulo 5.7, MM-15), de menor a mayor gravedad. La precedencia con la que
/// se asigna está en <c>ReglasMonotributo.NivelAlerta</c>.
/// </summary>
public enum NivelAlertaMonotributoEnum
{
    /// <summary>Los ingresos de los últimos 12 meses están por debajo del 80 % del tope de la categoría declarada.</summary>
    Ok = 0,

    /// <summary>Los ingresos están entre el 80 % y el 100 % del tope de la categoría declarada.</summary>
    Atencion = 1,

    /// <summary>Los ingresos superan el tope de la categoría declarada: en la recategorización habrá que subir.</summary>
    SuperaCategoria = 2,

    /// <summary>Los ingresos superan el 90 % del tope de la categoría máxima: la exclusión del régimen está cerca.</summary>
    RiesgoExclusion = 3,

    /// <summary>Los ingresos superan el tope de la categoría máxima: exclusión de pleno derecho.</summary>
    Excluido = 4
}
