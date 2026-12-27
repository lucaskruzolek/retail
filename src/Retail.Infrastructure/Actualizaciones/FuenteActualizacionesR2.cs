using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Retail.Application.DTOs.Actualizaciones;
using Retail.Application.Interfaces.Infrastructure;

namespace Retail.Infrastructure.Actualizaciones;

/// <summary>
/// Lee el bucket de actualizaciones de Cloudflare R2 por su dominio público (AU-12). Solo hace <c>GET</c>: las PC nunca
/// escriben en el bucket.
/// </summary>
/// <remarks>
/// <para>
/// <b>Plazos propios.</b> El <see cref="HttpClient"/> se registra con <c>Timeout = Infinite</c> porque ese único valor
/// aplicaría igual a un manifiesto de 1 KB (30 s es mucho) y a un paquete de 200 MB (30 s es poco). Cada operación
/// tiene su plazo mediante un <see cref="CancellationTokenSource"/> enlazado al del llamador.
/// </para>
/// <para>
/// <b>Traducción obligatoria.</b> Un plazo vencido se manifiesta como <see cref="OperationCanceledException"/>, igual que
/// una cancelación del operador. Se distinguen por el token del llamador: si no fue él, es una falla de red y se
/// relanza como <see cref="HttpRequestException"/>, que el agente convierte en "Postergada" (se reintenta en la próxima
/// ejecución). Si escapara como cancelación, la tarea terminaría como "Operación cancelada".
/// </para>
/// <para>
/// <b>Caché en el borde.</b> El manifiesto y su firma pueden servirse desde la caché de Cloudflare durante hasta 1 h
/// (AU-17), por eso el cliente no fuerza <c>no-cache</c>. Tras cada publicación el workflow purga esas dos URL; si
/// aun así una PC recibiera un par desfasado, la verificación de la firma lo rechaza y se reintenta en la próxima
/// ejecución.
/// </para>
/// </remarks>
public sealed class FuenteActualizacionesR2 : IFuenteActualizaciones
{
    /// <summary>
    /// Tope del paquete (1 GiB, el mismo que valida el manifiesto): un bucket comprometido no debe llenar el disco.
    /// </summary>
    private const long TamanoMaximoPaqueteBytes = 1L << 30;

    private const int TamanoBuffer = 81920;

    private static readonly TimeSpan PlazoManifiestoPorDefecto = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PlazoPaquetePorDefecto = TimeSpan.FromMinutes(30);

    private readonly HttpClient _http;
    private readonly TimeSpan _plazoManifiesto;
    private readonly TimeSpan _plazoPaquete;

    [ActivatorUtilitiesConstructor]
    public FuenteActualizacionesR2(HttpClient http)
        : this(http, PlazoManifiestoPorDefecto, PlazoPaquetePorDefecto)
    {
    }

    /// <summary>
    /// Permite que las pruebas usen plazos de milisegundos.
    /// </summary>
    internal FuenteActualizacionesR2(HttpClient http, TimeSpan plazoManifiesto, TimeSpan plazoPaquete)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _plazoManifiesto = plazoManifiesto;
        _plazoPaquete = plazoPaquete;
    }

    public async Task<ManifiestoFirmadoDto> ObtenerManifiestoAsync(string canal, CancellationToken cancellationToken = default)
    {
        ValidarCanal(canal);

        var contenido = await DescargarBytesAsync($"canales/{canal}/manifiesto.json", cancellationToken);
        var firma = await DescargarBytesAsync($"canales/{canal}/manifiesto.json.sig", cancellationToken);

        return new ManifiestoFirmadoDto(contenido, firma);
    }

    public async Task<DescargaPaqueteDto> DescargarPaqueteAsync(
        string rutaRelativa,
        string rutaDestino,
        Func<long, Task>? alAvanzar = null,
        CancellationToken cancellationToken = default)
    {
        ValidarRutaRelativa(rutaRelativa);
        ArgumentException.ThrowIfNullOrWhiteSpace(rutaDestino);

        using var plazo = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        plazo.CancelAfter(_plazoPaquete);

        try
        {
            return await CopiarAArchivoAsync(rutaRelativa, rutaDestino, alAvanzar, plazo.Token);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            BorrarParcial(rutaDestino);
            throw new HttpRequestException(
                $"Se agotó el plazo de descarga del paquete ({_plazoPaquete.TotalMinutes:N0} min).",
                ex);
        }
        catch
        {
            // Un archivo a medias no debe quedar: la próxima ejecución lo recrea desde cero.
            BorrarParcial(rutaDestino);
            throw;
        }
    }

    private async Task<byte[]> DescargarBytesAsync(string ruta, CancellationToken cancellationToken)
    {
        using var plazo = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        plazo.CancelAfter(_plazoManifiesto);

        try
        {
            using var pedido = new HttpRequestMessage(HttpMethod.Get, ruta);

            // No se fuerza el salto de caché: el manifiesto puede salir de la caché del borde de Cloudflare (hasta 1 h,
            // AU-17). La frescura tras una publicación la garantiza la purga del workflow; y un par manifiesto/firma
            // desfasado es inofensivo, porque la verificación de la firma lo rechaza y la próxima ejecución reintenta.

            using var respuesta = await _http.SendAsync(pedido, plazo.Token);
            respuesta.EnsureSuccessStatusCode();

            return await respuesta.Content.ReadAsByteArrayAsync(plazo.Token);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HttpRequestException(
                $"Se agotó el plazo de consulta al servidor de actualizaciones ({_plazoManifiesto.TotalSeconds:N0} s).",
                ex);
        }
    }

    private async Task<DescargaPaqueteDto> CopiarAArchivoAsync(
        string rutaRelativa,
        string rutaDestino,
        Func<long, Task>? alAvanzar,
        CancellationToken cancellationToken)
    {
        var carpeta = Path.GetDirectoryName(Path.GetFullPath(rutaDestino));
        if (!string.IsNullOrEmpty(carpeta))
        {
            Directory.CreateDirectory(carpeta);
        }

        // ResponseHeadersRead: SendAsync vuelve al recibir los encabezados y el cuerpo se lee como flujo. Sin esto,
        // HttpClient bufferizaría el ZIP entero en memoria (RNF-03).
        using var pedido = new HttpRequestMessage(HttpMethod.Get, rutaRelativa);
        using var respuesta = await _http.SendAsync(pedido, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        respuesta.EnsureSuccessStatusCode();

        if (respuesta.Content.Headers.ContentLength > TamanoMaximoPaqueteBytes)
        {
            throw new InvalidOperationException("El paquete anunciado supera el tamaño máximo permitido (1 GiB).");
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long total = 0;
        var buffer = new byte[TamanoBuffer];

        await using (var origen = await respuesta.Content.ReadAsStreamAsync(cancellationToken))
        await using (var destino = new FileStream(
            rutaDestino, FileMode.Create, FileAccess.Write, FileShare.None, TamanoBuffer, useAsync: true))
        {
            int leidos;
            while ((leidos = await origen.ReadAsync(buffer, cancellationToken)) > 0)
            {
                total += leidos;
                if (total > TamanoMaximoPaqueteBytes)
                {
                    throw new InvalidOperationException("El paquete descargado supera el tamaño máximo permitido (1 GiB).");
                }

                hash.AppendData(buffer, 0, leidos);
                await destino.WriteAsync(buffer.AsMemory(0, leidos), cancellationToken);
                if (alAvanzar is not null)
                {
                    await alAvanzar(total);
                }
            }
        }

        return new DescargaPaqueteDto(Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant(), total);
    }

    private static void BorrarParcial(string rutaDestino)
    {
        try
        {
            File.Delete(rutaDestino);
        }
        catch (IOException)
        {
            // Si no se puede borrar, la próxima descarga lo sobrescribe: no se enmascara el error original.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void ValidarCanal(string canal)
    {
        // El canal forma parte de la URL: restringirlo evita que "../" o un "?" cambien el recurso pedido.
        if (string.IsNullOrEmpty(canal) || !canal.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'))
        {
            throw new ArgumentException("El canal solo admite letras minúsculas, dígitos y guiones.", nameof(canal));
        }
    }

    private static void ValidarRutaRelativa(string rutaRelativa)
    {
        if (string.IsNullOrWhiteSpace(rutaRelativa)
            || rutaRelativa[0] is '/' or '\\'
            || rutaRelativa.Contains("..", StringComparison.Ordinal)
            || rutaRelativa.Contains("://", StringComparison.Ordinal))
        {
            throw new ArgumentException("La ruta del paquete debe ser relativa al bucket.", nameof(rutaRelativa));
        }
    }
}
