using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Retail.Infrastructure.Nube;

namespace Retail.Infrastructure.IntegrationTests.Nube;

/// <summary>Doble de la API de la nube: guarda en memoria las filas que se le envían y registra los pedidos.</summary>
internal sealed partial class NubeEnMemoria : HttpMessageHandler
{
    public const string Url = "https://nube.prueba";

    public Dictionary<string, Dictionary<string, JsonObject>> Tablas { get; } = [];

    public List<(HttpMethod Metodo, string Recurso, string? Cuerpo)> Pedidos { get; } = [];

    /// <summary>Permite responder otra cosa; <c>null</c> sigue el comportamiento normal.</summary>
    public Func<HttpRequestMessage, HttpResponseMessage?>? Interceptar { get; set; }

    public ClienteNube CrearCliente()
    {
        return new ClienteNube(
            new HttpClient(this, disposeHandler: false),
            new NubeOptions { Url = Url, ClavePublica = "publica", TokenCifrado = "cifrado" },
            cifrado => $"claro-{cifrado}");
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var recurso = Uri.UnescapeDataString(request.RequestUri!.PathAndQuery)["/rest/v1/".Length..];
        var cuerpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Pedidos.Add((request.Method, recurso, cuerpo));

        if (Interceptar?.Invoke(request) is { } respuesta)
        {
            return respuesta;
        }

        var tabla = recurso.Split('?')[0];
        if (!Tablas.TryGetValue(tabla, out var filas))
        {
            Tablas[tabla] = filas = [];
        }

        if (request.Method == HttpMethod.Post)
        {
            var clave = Clave().Match(recurso).Groups[1].Value;
            foreach (var fila in JsonNode.Parse(cuerpo!)!.AsArray())
            {
                filas[fila![clave]!.ToString()] = fila.AsObject();
            }
        }
        else if (request.Method == HttpMethod.Delete)
        {
            var lista = ListaDeClaves().Match(recurso);
            foreach (var clave in lista.Success ? lista.Groups[1].Value.Split(',') : filas.Keys.ToArray())
            {
                filas.Remove(clave);
            }
        }

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]") };
    }

    [GeneratedRegex(@"on_conflict=(\w+)")]
    private static partial Regex Clave();

    [GeneratedRegex(@"in\.\(([^)]*)\)")]
    private static partial Regex ListaDeClaves();
}
