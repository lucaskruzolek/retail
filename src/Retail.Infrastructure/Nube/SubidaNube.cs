using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Retail.Application.DTOs.Nube;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Infrastructure.Configuracion;
using Retail.Infrastructure.Persistence.Context;

namespace Retail.Infrastructure.Nube;

/// <summary>
/// Mantiene al día la copia de la base en la nube. Recorre cada tabla por páginas, compara cada fila con la huella de lo
/// último que se subió y envía solo las diferencias.
/// </summary>
/// <remarks>
/// Cada página se lee completa y se cierra antes de usar la red: la subida nunca retiene bloqueos sobre tablas que las cajas
/// están usando. Una fila cuenta como subida recién cuando la nube la confirmó, y repetir un envío no duplica nada, así que
/// un corte a mitad de camino se retoma en la próxima ejecución.
/// </remarks>
public sealed class SubidaNube : ISubidaNube
{
    public const string NombreArchivoEstado = "sincronizacion-nube.estado";

    private const int FilasPorPagina = 5000;
    private const int FilasPorEnvio = 500;

    private static readonly TimeSpan Plazo = TimeSpan.FromSeconds(120);

    private readonly RetailDbContext _contexto;
    private readonly ClienteNube _cliente;
    private readonly ILogger<SubidaNube> _logger;
    private readonly string _rutaEstado;

    public SubidaNube(RetailDbContext contexto, ClienteNube cliente, ILogger<SubidaNube> logger)
        : this(contexto, cliente, logger, Path.Combine(ConfiguracionLocal.ObtenerCarpeta(), NombreArchivoEstado))
    {
    }

    internal SubidaNube(RetailDbContext contexto, ClienteNube cliente, ILogger<SubidaNube> logger, string rutaEstado)
    {
        _contexto = contexto ?? throw new ArgumentNullException(nameof(contexto));
        _cliente = cliente ?? throw new ArgumentNullException(nameof(cliente));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _rutaEstado = rutaEstado;
    }

    public bool EstaConfigurada => _cliente.EstaConfigurada;

    public async Task<ResultadoSubidaNubeDto> SubirAsync(bool completa, CancellationToken cancellationToken = default)
    {
        using var bloqueo = TomarBloqueo();

        if (completa)
        {
            File.Delete(_rutaEstado);
        }

        var estado = EstadoDeLaCopia.Cargar(_rutaEstado, _cliente.Url);
        var subidas = 0;
        var borradas = 0;
        var alDia = new List<object>();
        var conError = new List<string>();

        await _contexto.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            foreach (var tabla in TablaDeLaCopia.Obtener(_contexto.Model))
            {
                try
                {
                    var (filas, nuevas, quitadas) = await SubirTablaAsync(tabla, estado, cancellationToken);
                    subidas += nuevas;
                    borradas += quitadas;
                    alDia.Add(new { tabla = tabla.NombreEnLaNube, ultima_sincronizacion = DateTime.UtcNow, filas });
                }
                catch (NubeNoDisponibleException ex) when (ex.PedidoRechazado)
                {
                    // La nube respondió y rechazó esta tabla (por ejemplo, le falta una columna nueva): las demás siguen.
                    _logger.LogError(ex, "No se pudo actualizar la tabla {Tabla} en la nube", tabla.Nombre);
                    conError.Add(tabla.Nombre);
                }
            }

            if (alDia.Count > 0)
            {
                await SubirFilasAsync("sincronizaciones", "tabla", JsonSerializer.Serialize(alDia), cancellationToken);
            }
        }
        finally
        {
            await _contexto.Database.CloseConnectionAsync();
            estado.Guardar();
        }

        return new ResultadoSubidaNubeDto(subidas, borradas, conError);
    }

    private async Task<(int Filas, int Subidas, int Borradas)> SubirTablaAsync(TablaDeLaCopia tabla, EstadoDeLaCopia estado, CancellationToken cancellationToken)
    {
        var subido = estado.Obtener(tabla.Nombre);
        if (subido is null)
        {
            // Sin registro de lo subido no se sabe qué sobra en la nube: se vacía la tabla y se sube entera.
            await _cliente.EnviarAsync(
                HttpMethod.Delete, $"{tabla.NombreEnLaNube}?{tabla.ClaveEnLaNube}=not.is.null", null, "return=minimal", Plazo, cancellationToken);
            subido = estado.Iniciar(tabla.Nombre);
        }

        var sobrantes = subido.Keys.ToHashSet();
        var total = 0;
        var subidas = 0;
        var desde = int.MinValue;

        while (true)
        {
            var pagina = await LeerPaginaAsync(tabla, desde, cancellationToken);
            var cambios = new List<(int Id, string Fila, long Huella)>();
            foreach (var (id, fila) in pagina)
            {
                sobrantes.Remove(id);
                var huella = EstadoDeLaCopia.CalcularHuella(fila);
                if (!subido.TryGetValue(id, out var anterior) || anterior != huella)
                {
                    cambios.Add((id, fila, huella));
                }
            }

            foreach (var lote in cambios.Chunk(FilasPorEnvio))
            {
                await SubirFilasAsync(tabla.NombreEnLaNube, tabla.ClaveEnLaNube, $"[{string.Join(',', lote.Select(c => c.Fila))}]", cancellationToken);
                foreach (var (id, _, huella) in lote)
                {
                    subido[id] = huella;
                }
            }

            total += pagina.Count;
            subidas += cambios.Count;
            if (pagina.Count < FilasPorPagina)
            {
                break;
            }

            desde = pagina[^1].Id;
        }

        foreach (var lote in sobrantes.Chunk(FilasPorEnvio))
        {
            await _cliente.EnviarAsync(
                HttpMethod.Delete, $"{tabla.NombreEnLaNube}?{tabla.ClaveEnLaNube}=in.({string.Join(',', lote)})", null, "return=minimal", Plazo, cancellationToken);
            foreach (var id in lote)
            {
                subido.Remove(id);
            }
        }

        return (total, subidas, sobrantes.Count);
    }

    private async Task<List<(int Id, string Fila)>> LeerPaginaAsync(TablaDeLaCopia tabla, int desde, CancellationToken cancellationToken)
    {
        await using var comando = _contexto.Database.GetDbConnection().CreateCommand();
        comando.CommandText = tabla.ConsultaDePagina(FilasPorPagina);
        comando.Parameters.Add(new SqlParameter("@desde", SqlDbType.Int) { Value = desde });

        var filas = new List<(int, string)>();
        await using var lector = await comando.ExecuteReaderAsync(cancellationToken);
        while (await lector.ReadAsync(cancellationToken))
        {
            filas.Add((lector.GetInt32(0), lector.GetString(1)));
        }

        return filas;
    }

    private async Task SubirFilasAsync(string tabla, string clave, string json, CancellationToken cancellationToken)
    {
        await _cliente.EnviarAsync(
            HttpMethod.Post, $"{tabla}?on_conflict={clave}", json, "resolution=merge-duplicates,return=minimal", Plazo, cancellationToken);
    }

    /// <summary>Dos subidas a la vez se pisarían el registro de lo enviado.</summary>
    private FileStream TomarBloqueo()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_rutaEstado))!);
        try
        {
            return new FileStream(_rutaEstado + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException ex)
        {
            throw new NubeNoDisponibleException("Ya hay otra sincronización en curso en esta PC.", ex);
        }
    }
}
