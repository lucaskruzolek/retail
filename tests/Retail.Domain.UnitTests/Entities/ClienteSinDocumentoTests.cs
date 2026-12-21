using FluentAssertions;
using Retail.Domain.Common;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.UnitTests.TestData;
using Xunit;

namespace Retail.Domain.UnitTests.Entities;

/// <summary>
/// El documento (DNI, CUIT, etc.) de un cliente es opcional: un número en blanco significa "sin documento".
/// </summary>
public class ClienteSinDocumentoTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Crear_SinNumeroDeDocumento_QuedaSinTipoNiNumero(string? numero)
    {
        var cliente = Cliente.Crear("Ana Pérez", TipoDocumentoEnum.Dni, numero, CondicionIvaEnum.ConsumidorFinal);

        cliente.TipoDocumento.Should().BeNull();
        cliente.NumeroDocumento.Should().BeNull();
    }

    [Fact]
    public void Crear_ConDocumento_ConservaTipoYNumeroNormalizado()
    {
        var cliente = Cliente.Crear("Ana Pérez", TipoDocumentoEnum.Dni, "12.345.678", CondicionIvaEnum.ConsumidorFinal);

        cliente.TipoDocumento.Should().Be(TipoDocumentoEnum.Dni);
        cliente.NumeroDocumento.Should().Be("12345678");
    }

    [Fact]
    public void ActualizarDatos_QuitaElDocumento_LoDejaSinTipoNiNumero()
    {
        var cliente = Cliente.Crear("Ana Pérez", TipoDocumentoEnum.Dni, "12345678", CondicionIvaEnum.ConsumidorFinal);

        cliente.ActualizarDatos("Ana Pérez", TipoDocumentoEnum.Dni, "", CondicionIvaEnum.ConsumidorFinal, null, null, null);

        cliente.TipoDocumento.Should().BeNull();
        cliente.NumeroDocumento.Should().BeNull();
    }

    [Fact]
    public void Crear_DocumentoCompletadoConFormatoInvalido_LanzaDomainException()
    {
        var act = () => Cliente.Crear("Ana Pérez", TipoDocumentoEnum.Dni, "123", CondicionIvaEnum.ConsumidorFinal);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Crear_SinDocumentoYTipoCuit_ValidaElNombreComoPersona()
    {
        // Sin número, el tipo elegido no cuenta: una razón social con dígitos no es un nombre de persona.
        var act = () => Cliente.Crear("3M Argentina S.A.", TipoDocumentoEnum.Cuit, null, CondicionIvaEnum.ConsumidorFinal);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Crear_ResponsableInscriptoSinDocumento_LanzaDomainException()
    {
        var act = () => Cliente.Crear("Acme S.R.L.", TipoDocumentoEnum.Cuit, null, CondicionIvaEnum.ResponsableInscripto);

        act.Should().Throw<DomainException>().WithMessage("*CUIT*");
    }

    [Fact]
    public void ReceptorFiscalDesde_ClienteSinDocumento_NoTieneTipoNiNumero()
    {
        var cliente = Cliente.Crear("Ana Pérez", TipoDocumentoEnum.Dni, null, CondicionIvaEnum.ConsumidorFinal);

        var receptor = Retail.Domain.ValueObjects.ReceptorFiscal.Desde(cliente);

        receptor.TipoDocumento.Should().BeNull();
        receptor.NumeroDocumento.Should().BeNull();
    }

    [Fact]
    public void ExigirIdentificacionDelReceptor_ClienteSinDocumentoSobreElTope_LanzaReceptorNoIdentificado()
    {
        // Cargar un cliente sin documento no puede esquivar el tope de identificación (FE-20).
        var cliente = Cliente.Crear("Ana Pérez", TipoDocumentoEnum.Dni, null, CondicionIvaEnum.ConsumidorFinal);

        var act = () => ReglasComprobanteFiscal.ExigirIdentificacionDelReceptor(
            CondicionFiscalEmisorEnum.Monotributo, 500_000m, 400_000m, cliente);

        act.Should().Throw<ReceptorNoIdentificadoException>();
    }

    [Fact]
    public void ExigirIdentificacionDelReceptor_ClienteSinDocumentoBajoElTope_NoLanza()
    {
        var cliente = Cliente.Crear("Ana Pérez", TipoDocumentoEnum.Dni, null, CondicionIvaEnum.ConsumidorFinal);

        var act = () => ReglasComprobanteFiscal.ExigirIdentificacionDelReceptor(
            CondicionFiscalEmisorEnum.Monotributo, 1_000m, 400_000m, cliente);

        act.Should().NotThrow();
    }
}
