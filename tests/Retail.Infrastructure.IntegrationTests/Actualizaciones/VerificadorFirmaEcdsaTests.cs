using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Retail.Infrastructure.Actualizaciones;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Actualizaciones;

/// <summary>
/// Firma del manifiesto (AU-4, RNF-13): solo una firma hecha con la clave privada correspondiente es válida.
/// </summary>
public class VerificadorFirmaEcdsaTests
{
    private static readonly byte[] Manifiesto = Encoding.UTF8.GetBytes("""{"version":"1.3.0"}""");

    [Fact]
    public void EsValida_FirmaHechaConLaClaveCorrespondiente_DevuelveTrue()
    {
        using var par = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var verificador = new VerificadorFirmaEcdsa(par.ExportSubjectPublicKeyInfoPem());
        var firma = par.SignData(Manifiesto, HashAlgorithmName.SHA256);

        verificador.EsValida(Manifiesto, firma).Should().BeTrue();
    }

    [Fact]
    public void EsValida_ContenidoAlterado_DevuelveFalse()
    {
        using var par = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var verificador = new VerificadorFirmaEcdsa(par.ExportSubjectPublicKeyInfoPem());
        var firma = par.SignData(Manifiesto, HashAlgorithmName.SHA256);
        var alterado = Encoding.UTF8.GetBytes("""{"version":"9.9.9"}""");

        verificador.EsValida(alterado, firma).Should().BeFalse();
    }

    [Fact]
    public void EsValida_FirmaDeOtraClave_DevuelveFalse()
    {
        using var par = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var otra = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var verificador = new VerificadorFirmaEcdsa(par.ExportSubjectPublicKeyInfoPem());
        var firmaAjena = otra.SignData(Manifiesto, HashAlgorithmName.SHA256);

        verificador.EsValida(Manifiesto, firmaAjena).Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(63)]
    [InlineData(65)]
    [InlineData(72)]
    public void EsValida_FirmaDeLargoIncorrecto_DevuelveFalseSinLanzar(int largo)
    {
        using var par = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var verificador = new VerificadorFirmaEcdsa(par.ExportSubjectPublicKeyInfoPem());

        var resultado = () => verificador.EsValida(Manifiesto, new byte[largo]);

        resultado.Should().NotThrow().Subject.Should().BeFalse();
    }

    [Fact]
    public void EsValida_FirmaDeCeros_DevuelveFalse()
    {
        using var par = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var verificador = new VerificadorFirmaEcdsa(par.ExportSubjectPublicKeyInfoPem());

        verificador.EsValida(Manifiesto, new byte[64]).Should().BeFalse();
    }

    [Fact]
    public void Constructor_ClaveIlegible_Lanza()
    {
        var crear = () => new VerificadorFirmaEcdsa("esto no es un PEM");

        crear.Should().Throw<Exception>();
    }

    [Fact]
    public void CrearConClaveEmbebida_CargaElRecursoYVerificaConLaClaveDelProducto()
    {
        var verificador = VerificadorFirmaEcdsa.CrearConClaveEmbebida();

        // No se puede firmar sin la clave privada (que no se versiona): alcanza con comprobar que la clave embebida carga y
        // rechaza una firma que no es suya.
        verificador.EsValida(Manifiesto, new byte[64]).Should().BeFalse();
    }
}
