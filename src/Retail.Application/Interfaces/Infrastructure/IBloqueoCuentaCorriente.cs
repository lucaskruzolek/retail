namespace Retail.Application.Interfaces.Infrastructure;

/// <summary>
/// Bloqueo entre terminales por cuenta corriente. Serializa la liquidación de la cuenta y la factura suelta de una de sus
/// ventas (Módulo 5.10, §4.4).
/// </summary>
/// <remarks>
/// Es un <i>write skew</i>: la liquidación guarda en una tabla y la factura suelta en otra, así que ningún índice único ni
/// <c>rowversion</c> impide que la misma venta termine en dos facturas. Con el bloqueo, la segunda operación lee lo que
/// guardó la primera.
/// </remarks>
public interface IBloqueoCuentaCorriente
{
    /// <summary>
    /// Toma el bloqueo exclusivo de la cuenta. Dura hasta liberar el objeto devuelto, después de guardar los cambios. Si no
    /// se obtiene tras una espera breve, lanza <c>ConflictoDeConcurrenciaException</c>.
    /// </summary>
    Task<IAsyncDisposable> AdquirirAsync(int idCliente, CancellationToken cancellationToken = default);
}
