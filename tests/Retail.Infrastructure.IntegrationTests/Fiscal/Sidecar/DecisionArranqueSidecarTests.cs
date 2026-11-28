using FluentAssertions;
using Retail.Infrastructure.ExternalServices.ArcaSdk;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Fiscal.Sidecar;

/// <summary>Tabla de verdad de la regla de arranque del sidecar (FE-24).</summary>
public sealed class DecisionArranqueSidecarTests
{
    [Theory]
    [InlineData(true, false, false, false)]
    [InlineData(true, false, true, true)]
    [InlineData(true, true, true, true)]
    [InlineData(false, true, false, false)]
    [InlineData(false, true, true, true)]
    public void Evaluar_ConEmuladorOSidecarSano_NoHaceNada(bool usaEmulador, bool responde, bool existeNode, bool existeSidecar)
    {
        var decision = DecisionArranqueSidecar.Evaluar(usaEmulador, responde, existeNode, existeSidecar);

        decision.Accion.Should().Be(AccionArranqueSidecar.NoHacerNada);
    }

    [Fact]
    public void Evaluar_ConSidecarCaidoYRutas_Lanza()
    {
        var decision = DecisionArranqueSidecar.Evaluar(false, false, true, true);

        decision.Accion.Should().Be(AccionArranqueSidecar.Lanzar);
        decision.Motivo.Should().BeNull();
    }

    [Fact]
    public void Evaluar_ConSidecarCaidoSinNode_NoSePuedeLanzar()
    {
        var decision = DecisionArranqueSidecar.Evaluar(false, false, false, true);

        decision.Accion.Should().Be(AccionArranqueSidecar.NoSePuedeLanzar);
        decision.Motivo.Should().Contain("RutaNode");
    }

    [Fact]
    public void Evaluar_ConSidecarCaidoSinBundle_NoSePuedeLanzar()
    {
        var decision = DecisionArranqueSidecar.Evaluar(false, false, true, false);

        decision.Accion.Should().Be(AccionArranqueSidecar.NoSePuedeLanzar);
        decision.Motivo.Should().Contain("RutaSidecar");
    }

    [Fact]
    public void Evaluar_ConSidecarCaidoSinRutas_NoSePuedeLanzar()
    {
        var decision = DecisionArranqueSidecar.Evaluar(false, false, false, false);

        decision.Accion.Should().Be(AccionArranqueSidecar.NoSePuedeLanzar);
    }
}
