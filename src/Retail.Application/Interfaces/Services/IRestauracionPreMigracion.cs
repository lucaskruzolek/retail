namespace Retail.Application.Interfaces.Services;

/// <summary>
/// Vuelta atrás automática de una actualización fallida (AU-22). No pide credenciales, así que se registra solo en
/// <c>AddAdministracionSistema</c>: la aplicación no puede ejecutarla.
/// </summary>
public interface IRestauracionPreMigracion
{
    /// <summary>
    /// Restaura la copia <c>PreMigracion</c> verificada más reciente tomada desde <paramref name="desdeUtc"/>. Devuelve
    /// <c>false</c> si no hay ninguna: sin copia no se migró nada y la base no cambió. La base reemplazada se conserva como
    /// base anterior.
    /// </summary>
    /// <remarks>
    /// El llamador garantiza que nadie trabajó desde la copia (sesiones cerradas e ingresos bloqueados): por eso no se exige
    /// la caja cerrada ni se toma otra copia previa.
    /// </remarks>
    Task<bool> RestaurarAsync(DateTime desdeUtc, CancellationToken cancellationToken = default);
}
