using Microsoft.EntityFrameworkCore;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Infrastructure.Persistence.Context;

namespace Retail.Infrastructure.Persistence.Concurrencia;

/// <summary>
/// Bloqueo por cuenta corriente con <c>sp_getapplock</c> (ver <see cref="BloqueoDeAplicacionSqlServer"/>). El recurso lleva
/// la base y el cliente: dos cuentas distintas no se esperan.
/// </summary>
public class SqlServerBloqueoCuentaCorriente : IBloqueoCuentaCorriente
{
    private const string PrefijoRecurso = "Retail.CuentaCorriente.";

    private readonly RetailDbContext _context;
    private readonly TimeSpan _espera;

    public SqlServerBloqueoCuentaCorriente(RetailDbContext context, TimeSpan? espera = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _espera = espera ?? SqlServerBloqueoGerentes.EsperaPorDefecto;
    }

    public async Task<IAsyncDisposable> AdquirirAsync(int idCliente, CancellationToken cancellationToken = default)
    {
        var cadena = _context.Database.GetConnectionString()
            ?? throw new InvalidOperationException("No hay una cadena de conexión configurada para la base.");

        var recurso = $"{PrefijoRecurso}{BloqueoDeAplicacionSqlServer.ObtenerNombreDeBase(cadena)}.{idCliente}";
        var bloqueo = await BloqueoDeAplicacionSqlServer.TomarAsync(cadena, recurso, "Exclusive", _espera, cancellationToken);

        return bloqueo
            ?? throw new ConflictoDeConcurrenciaException(
                "Otra terminal está trabajando con la cuenta de este cliente. Intente de nuevo en unos segundos.");
    }
}
