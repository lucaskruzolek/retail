using System.Net;
using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Retail.Infrastructure.Actualizaciones;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Actualizaciones;

/// <summary>
/// Lectura del bucket (AU-12) con un <see cref="HttpMessageHandler"/> falso: sin red.
/// </summary>
public sealed class FuenteActualizacionesR2Tests : IDisposable
{
    private static readonly Uri Base = new("https://actualizaciones.ejemplo.test/");

    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "retail-fuente-" + Guid.NewGuid().ToString("N"));

    public FuenteActualizacionesR2Tests()
    {
        Directory.CreateDirectory(_carpeta);
    }

    public void Dispose()
    {
        Directory.Delete(_carpeta, recursive: true);
    }

    [Fact]
    public async Task ObtenerManifiestoAsync_CanalValido_DevuelveLosBytesDelManifiestoYDeLaFirma()
    {
        var pedidos = new List<HttpRequestMessage>();
        var manejador = new ManejadorFalso((pedido, _) =>
        {
            pedidos.Add(pedido);
            var cuerpo = pedido.RequestUri!.AbsolutePath.EndsWith(".sig", StringComparison.Ordinal)
                ? new byte[] { 1, 2, 3 }
                : Encoding.UTF8.GetBytes("{}");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(cuerpo) });
        });
        var fuente = Crear(manejador);

        var resultado = await fuente.ObtenerManifiestoAsync("estable");

        resultado.Contenido.Should().Equal(Encoding.UTF8.GetBytes("{}"));
        resultado.Firma.Should().Equal(1, 2, 3);
        pedidos.Select(p => p.RequestUri!.AbsolutePath)
            .Should().Equal("/canales/estable/manifiesto.json", "/canales/estable/manifiesto.json.sig");
        // No se fuerza el salto de la caché del borde (AU-17): la frescura la garantiza la purga del workflow.
        pedidos.Should().OnlyContain(p => p.Headers.CacheControl == null || !p.Headers.CacheControl.NoCache);
        pedidos.Should().OnlyContain(p => !p.Headers.Contains("Pragma"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("../secreto")]
    [InlineData("Estable")]
    [InlineData("a b")]
    [InlineData("piloto?x=1")]
    public async Task ObtenerManifiestoAsync_CanalInvalido_LanzaArgumentException(string canal)
    {
        var fuente = Crear(new ManejadorFalso((_, _) => throw new InvalidOperationException("no debe pedir nada")));

        var accion = () => fuente.ObtenerManifiestoAsync(canal);

        await accion.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task ObtenerManifiestoAsync_ServidorResponde404_LanzaHttpRequestException()
    {
        var fuente = Crear(new ManejadorFalso((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound))));

        var accion = () => fuente.ObtenerManifiestoAsync("estable");

        await accion.Should().ThrowAsync<HttpRequestException>();
    }

    [Fact]
    public async Task ObtenerManifiestoAsync_PlazoVencido_LanzaHttpRequestExceptionYNoUnaCancelacion()
    {
        var fuente = Crear(new ManejadorFalso(EsperarHastaCancelar), plazoManifiesto: TimeSpan.FromMilliseconds(100));

        var accion = () => fuente.ObtenerManifiestoAsync("estable");

        // Si escapara como OperationCanceledException, la tarea terminaría como "Operación cancelada" en lugar de postergarse.
        var excepcion = await accion.Should().ThrowAsync<HttpRequestException>();
        excepcion.Which.Should().NotBeAssignableTo<OperationCanceledException>();
    }

    [Fact]
    public async Task ObtenerManifiestoAsync_CancelaElLlamador_LanzaOperationCanceledException()
    {
        var fuente = Crear(new ManejadorFalso(EsperarHastaCancelar));
        using var cancelacion = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        var accion = () => fuente.ObtenerManifiestoAsync("estable", cancelacion.Token);

        await accion.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task DescargarPaqueteAsync_PaqueteValido_CalculaHashYTamanoYEscribeElArchivo()
    {
        var contenido = RandomNumberGenerator.GetBytes(3 * 1024 * 1024 + 17);
        Uri? pedida = null;
        var fuente = Crear(new ManejadorFalso((pedido, _) =>
        {
            pedida = pedido.RequestUri;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new MemoryStream(contenido))
            });
        }));
        var destino = Path.Combine(_carpeta, "descargas", "paquete.zip");
        var avances = new List<long>();

        var descarga = await fuente.DescargarPaqueteAsync("paquetes/1.3.0/Retail-POS-win-x64.zip", destino, total =>
        {
            avances.Add(total);
            return Task.CompletedTask;
        });

        descarga.TamanoBytes.Should().Be(contenido.Length);
        avances.Should().BeInAscendingOrder().And.EndWith(contenido.Length);
        descarga.Sha256.Should().Be(Convert.ToHexString(SHA256.HashData(contenido)).ToLowerInvariant());
        (await File.ReadAllBytesAsync(destino)).Should().Equal(contenido);
        pedida!.AbsolutePath.Should().Be("/paquetes/1.3.0/Retail-POS-win-x64.zip");
    }

    [Fact]
    public async Task DescargarPaqueteAsync_ServidorResponde404_LanzaHttpRequestExceptionYNoDejaArchivo()
    {
        var fuente = Crear(new ManejadorFalso((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound))));
        var destino = Path.Combine(_carpeta, "paquete.zip");

        var accion = () => fuente.DescargarPaqueteAsync("paquetes/x.zip", destino);

        await accion.Should().ThrowAsync<HttpRequestException>();
        File.Exists(destino).Should().BeFalse();
    }

    [Fact]
    public async Task DescargarPaqueteAsync_LaConexionSeCortaALaMitad_BorraElArchivoParcial()
    {
        var fuente = Crear(new ManejadorFalso((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new FlujoQueFalla(new byte[1000]))
        })));
        var destino = Path.Combine(_carpeta, "paquete.zip");

        var accion = () => fuente.DescargarPaqueteAsync("paquetes/x.zip", destino);

        await accion.Should().ThrowAsync<IOException>();
        File.Exists(destino).Should().BeFalse();
    }

    [Fact]
    public async Task DescargarPaqueteAsync_PlazoVencido_LanzaHttpRequestExceptionYBorraElArchivoParcial()
    {
        var fuente = Crear(
            new ManejadorFalso((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new FlujoQueSeBloquea(new byte[1000]))
            })),
            plazoPaquete: TimeSpan.FromMilliseconds(200));
        var destino = Path.Combine(_carpeta, "paquete.zip");

        var accion = () => fuente.DescargarPaqueteAsync("paquetes/x.zip", destino);

        await accion.Should().ThrowAsync<HttpRequestException>();
        File.Exists(destino).Should().BeFalse();
    }

    [Fact]
    public async Task DescargarPaqueteAsync_CancelaElLlamador_LanzaOperationCanceledExceptionYBorraElArchivoParcial()
    {
        var fuente = Crear(new ManejadorFalso((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new FlujoQueSeBloquea(new byte[1000]))
        })));
        var destino = Path.Combine(_carpeta, "paquete.zip");
        using var cancelacion = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        var accion = () => fuente.DescargarPaqueteAsync("paquetes/x.zip", destino, cancellationToken: cancelacion.Token);

        await accion.Should().ThrowAsync<OperationCanceledException>();
        File.Exists(destino).Should().BeFalse();
    }

    [Fact]
    public async Task DescargarPaqueteAsync_AnunciaMasDeUnGiB_LanzaYNoDescarga()
    {
        var fuente = Crear(new ManejadorFalso((_, _) =>
        {
            var contenido = new StreamContent(new MemoryStream(new byte[10]));
            contenido.Headers.ContentLength = (1L << 30) + 1;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = contenido });
        }));
        var destino = Path.Combine(_carpeta, "paquete.zip");

        var accion = () => fuente.DescargarPaqueteAsync("paquetes/x.zip", destino);

        await accion.Should().ThrowAsync<InvalidOperationException>();
        File.Exists(destino).Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("/paquetes/x.zip")]
    [InlineData("..\\x.zip")]
    [InlineData("paquetes/../../x.zip")]
    [InlineData("https://otro.sitio/x.zip")]
    public async Task DescargarPaqueteAsync_RutaNoRelativa_LanzaArgumentException(string ruta)
    {
        var fuente = Crear(new ManejadorFalso((_, _) => throw new InvalidOperationException("no debe pedir nada")));

        var accion = () => fuente.DescargarPaqueteAsync(ruta, Path.Combine(_carpeta, "x.zip"));

        await accion.Should().ThrowAsync<ArgumentException>();
    }

    private static async Task<HttpResponseMessage> EsperarHastaCancelar(HttpRequestMessage pedido, CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        throw new InvalidOperationException("Inalcanzable: la espera solo termina cancelada.");
    }

    private static FuenteActualizacionesR2 Crear(
        ManejadorFalso manejador,
        TimeSpan? plazoManifiesto = null,
        TimeSpan? plazoPaquete = null)
    {
        var cliente = new HttpClient(manejador) { BaseAddress = Base, Timeout = Timeout.InfiniteTimeSpan };
        return new FuenteActualizacionesR2(
            cliente,
            plazoManifiesto ?? TimeSpan.FromSeconds(30),
            plazoPaquete ?? TimeSpan.FromMinutes(30));
    }

    private sealed class ManejadorFalso(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            responder(request, cancellationToken);
    }

    /// <summary>
    /// Entrega los bytes dados y después se bloquea hasta que lo cancelen (una conexión colgada).
    /// </summary>
    private sealed class FlujoQueSeBloquea(byte[] inicio) : Stream
    {
        private readonly MemoryStream _inicio = new(inicio);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var leidos = await _inicio.ReadAsync(buffer, cancellationToken);
            if (leidos > 0)
            {
                return leidos;
            }

            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>
    /// Entrega los bytes dados y después falla como una conexión cortada.
    /// </summary>
    private sealed class FlujoQueFalla(byte[] inicio) : Stream
    {
        private readonly MemoryStream _inicio = new(inicio);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var leidos = await _inicio.ReadAsync(buffer, cancellationToken);
            return leidos > 0 ? leidos : throw new IOException("Conexión cortada.");
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
