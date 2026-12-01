using FluentAssertions;
using Retail.Infrastructure.ExternalServices.ArcaSdk;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Fiscal.Sidecar;

/// <summary>Tabla de verdad de la regla pura de supervisión (FE-38, FE-39) y de la espera creciente (FE-40).</summary>
public sealed class DecisionSupervisionSidecarTests
{
    [Theory]
    [InlineData(true, 0, false, true, true, "Seguir")]
    [InlineData(true, 5, false, true, true, "Seguir")]
    [InlineData(false, 1, false, true, true, "Seguir")]
    [InlineData(false, 2, false, true, true, "Relanzar")]
    [InlineData(false, 7, false, true, true, "Relanzar")]
    [InlineData(false, 0, true, true, true, "Relanzar")]
    [InlineData(false, 1, true, true, true, "Relanzar")]
    [InlineData(false, 2, false, false, true, "NoSePuedeRelanzar")]
    [InlineData(false, 2, false, true, false, "NoSePuedeRelanzar")]
    [InlineData(false, 1, false, false, false, "Seguir")]
    public void Evaluar_SegunElChequeo_DecideLaAccion(
        bool responde,
        int fallos,
        bool procesoPropioTerminado,
        bool existeNode,
        bool existeSidecar,
        string esperada)
    {
        var decision = DecisionSupervisionSidecar.Evaluar(responde, fallos, procesoPropioTerminado, existeNode, existeSidecar);

        decision.Accion.ToString().Should().Be(esperada);
    }

    [Fact]
    public void Evaluar_FaltaNode_ExplicaElMotivo()
    {
        var decision = DecisionSupervisionSidecar.Evaluar(false, 2, false, existeNode: false, existeSidecar: true);

        decision.Motivo.Should().Contain("Node.js");
    }

    [Fact]
    public void Evaluar_FaltaElSidecarCompilado_ExplicaElMotivo()
    {
        var decision = DecisionSupervisionSidecar.Evaluar(false, 2, false, existeNode: true, existeSidecar: false);

        decision.Motivo.Should().Contain("sidecar compilado");
    }

    [Theory]
    [InlineData(0, 15)]
    [InlineData(1, 15)]
    [InlineData(2, 30)]
    [InlineData(3, 60)]
    [InlineData(4, 120)]
    [InlineData(5, 240)]
    [InlineData(6, 300)]
    [InlineData(20, 300)]
    [InlineData(1000, 300)]
    public void EsperaTrasRelanzamientosFallidos_Crece_ConTopeDeCincoMinutos(int intentos, int segundosEsperados)
    {
        var espera = DecisionSupervisionSidecar.EsperaTrasRelanzamientosFallidos(intentos, TimeSpan.FromSeconds(15));

        espera.Should().Be(TimeSpan.FromSeconds(segundosEsperados));
    }
}
