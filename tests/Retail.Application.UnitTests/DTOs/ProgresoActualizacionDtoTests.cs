using FluentAssertions;
using Retail.Application.DTOs.Actualizaciones;
using Xunit;

namespace Retail.Application.UnitTests.DTOs;

public class ProgresoActualizacionDtoTests
{
    [Theory]
    [InlineData("42 % · Descargando · parte 2", 42, "Descargando · parte 2")]
    [InlineData("250 % · Descargando", 100, "Descargando")]
    [InlineData("Esperando", null, "Esperando")]
    public void Interpretar_TextoConOSinPorcentaje_SeparaElAvanceDelDetalle(string texto, int? porcentaje, string detalle)
    {
        ProgresoActualizacionDto.Interpretar(texto).Should().Be(new ProgresoActualizacionDto(porcentaje, detalle));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void Interpretar_SinTexto_DevuelveNulo(string? texto)
    {
        ProgresoActualizacionDto.Interpretar(texto).Should().BeNull();
    }

    [Fact]
    public void ToString_SeVuelveAInterpretarIgual()
    {
        var progreso = new ProgresoActualizacionDto(42, "Descargando");

        ProgresoActualizacionDto.Interpretar(progreso.ToString()).Should().Be(progreso);
    }
}
