using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Retail.Application.Exceptions;
using Retail.Infrastructure.Security;

namespace Retail.Infrastructure.Nube;

/// <summary>
/// Cliente mínimo de la API REST de Supabase (PostgREST): agrega las credenciales, pone un plazo a cada pedido y traduce
/// toda falla a <see cref="NubeNoDisponibleException"/>.
/// </summary>
public sealed class ClienteNube
{
    private const int LargoMaximoDetalle = 300;

    private readonly HttpClient _http;
    private readonly NubeOptions _opciones;
    private readonly Func<string, string> _descifrar;

    [ActivatorUtilitiesConstructor]
    public ClienteNube(HttpClient http, IOptions<NubeOptions> opciones)
        : this(http, (opciones ?? throw new ArgumentNullException(nameof(opciones))).Value, ProtectorTokenNube.Descifrar)
    {
    }

    /// <summary>Permite que las pruebas usen un token sin DPAPI.</summary>
    internal ClienteNube(HttpClient http, NubeOptions opciones, Func<string, string> descifrar)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _opciones = opciones ?? throw new ArgumentNullException(nameof(opciones));
        _descifrar = descifrar ?? throw new ArgumentNullException(nameof(descifrar));
    }

    public bool EstaConfigurada => _opciones.EstaConfigurada;

    /// <summary>Identifica el proyecto: lo ya subido a otro no sirve para este.</summary>
    public string Url => _opciones.Url;

    /// <param name="recurso">Tabla y filtros, ya codificados (por ejemplo, <c>articulos?id_articulo=eq.1</c>).</param>
    /// <param name="json">Cuerpo del pedido, o <c>null</c>.</param>
    /// <param name="preferencia">Encabezado <c>Prefer</c> de PostgREST, o <c>null</c>.</param>
    /// <returns>El cuerpo de la respuesta.</returns>
    public async Task<string> EnviarAsync(
        HttpMethod metodo,
        string recurso,
        string? json,
        string? preferencia,
        TimeSpan plazo,
        CancellationToken cancellationToken)
    {
        using var pedido = CrearPedido(metodo, recurso, json, preferencia);
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limite.CancelAfter(plazo);

        try
        {
            using var respuesta = await _http.SendAsync(pedido, limite.Token);
            var cuerpo = await respuesta.Content.ReadAsStringAsync(limite.Token);
            if (respuesta.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new NubeNoDisponibleException("La nube no aceptó el token de esta PC: puede haber vencido.");
            }

            if (!respuesta.IsSuccessStatusCode)
            {
                var detalle = cuerpo.Length > LargoMaximoDetalle ? cuerpo[..LargoMaximoDetalle] : cuerpo;
                throw new NubeNoDisponibleException($"La nube rechazó el pedido ({(int)respuesta.StatusCode}): {detalle}") { PedidoRechazado = true };
            }

            return cuerpo;
        }
        catch (HttpRequestException ex)
        {
            throw new NubeNoDisponibleException("No se pudo conectar con la nube.", ex);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new NubeNoDisponibleException("La nube no respondió a tiempo.", ex);
        }
    }

    private HttpRequestMessage CrearPedido(HttpMethod metodo, string recurso, string? json, string? preferencia)
    {
        string token;
        try
        {
            token = _descifrar(_opciones.TokenCifrado);
        }
        catch (InvalidOperationException ex)
        {
            // Un token ilegible no debe impedir usar Retail: se informa como cualquier otra falla de la nube.
            throw new NubeNoDisponibleException(ex.Message, ex);
        }

        var pedido = new HttpRequestMessage(metodo, $"{_opciones.Url.Trim().TrimEnd('/')}/rest/v1/{recurso}");
        pedido.Headers.Add("apikey", _opciones.ClavePublica);
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (preferencia is not null)
        {
            pedido.Headers.Add("Prefer", preferencia);
        }

        if (json is not null)
        {
            pedido.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return pedido;
    }
}
