using FluentAssertions;
using Retail.Domain.Enums;
using Retail.Domain.UnitTests.TestData;
using Retail.Domain.ValueObjects;
using Xunit;

namespace Retail.Domain.UnitTests.ValueObjects;

public class ReceptorFiscalTests
{
    [Fact]
    public void Desde_ClienteConCuit_CopiaDocumentoYCondicion()
    {
        var cliente = ClientesDePrueba.Crear(condicionIva: CondicionIvaEnum.ResponsableInscripto);

        var receptor = ReceptorFiscal.Desde(cliente);

        receptor.TipoDocumento.Should().Be(TipoDocumentoEnum.Cuit);
        receptor.NumeroDocumento.Should().Be(cliente.NumeroDocumento);
        receptor.CondicionIva.Should().Be(CondicionIvaEnum.ResponsableInscripto);
        receptor.EsAnonimo.Should().BeFalse();
    }

    [Fact]
    public void Desde_ClienteNulo_LanzaArgumentNullException()
    {
        var act = () => ReceptorFiscal.Desde(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void ConsumidorFinalAnonimo_NoTieneDocumentoYEsConsumidorFinal()
    {
        var receptor = ReceptorFiscal.ConsumidorFinalAnonimo();

        receptor.TipoDocumento.Should().BeNull();
        receptor.NumeroDocumento.Should().BeNull();
        receptor.CondicionIva.Should().Be(CondicionIvaEnum.ConsumidorFinal);
        receptor.EsAnonimo.Should().BeTrue();
    }

    [Fact]
    public void ConsumidorFinalAnonimo_CadaLlamada_DevuelveUnaInstanciaNueva()
    {
        ReceptorFiscal.ConsumidorFinalAnonimo().Should().NotBeSameAs(ReceptorFiscal.ConsumidorFinalAnonimo());
    }
}
