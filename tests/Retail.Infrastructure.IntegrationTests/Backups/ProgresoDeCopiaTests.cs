using FluentAssertions;
using Retail.Infrastructure.Backups;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Backups;

/// <summary>
/// El avance de copias y restauraciones sale de los mensajes de <c>STATS = 10</c>, cuyo texto depende del idioma de
/// SQL Server. No usa la base: así el caso en español se prueba también en el CI, que corre un motor en inglés.
/// </summary>
public class ProgresoDeCopiaTests
{
    [Theory]
    [InlineData("10 percent processed.", 10)]
    [InlineData("10por ciento procesado.", 10)]
    [InlineData("100por ciento procesado.", 100)]
    public void InformarProgreso_MensajeDeAvance_InformaElPorcentaje(string mensaje, int esperado)
    {
        var progreso = new ProgresoRegistrado();

        ComandosSqlServer.InformarProgreso(mensaje, progreso);

        progreso.Valores.Should().Equal(esperado);
    }

    [Theory]
    [InlineData("Se han procesado 392 páginas para la base de datos 'model', archivo 'modeldev' en el archivo 1.")]
    [InlineData("BACKUP DATABASE successfully processed 393 pages.")]
    [InlineData("1000 pages processed.")]
    public void InformarProgreso_OtroMensajeDelMotor_NoInformaNada(string mensaje)
    {
        var progreso = new ProgresoRegistrado();

        ComandosSqlServer.InformarProgreso(mensaje, progreso);

        progreso.Valores.Should().BeEmpty();
    }

    private sealed class ProgresoRegistrado : IProgress<int>
    {
        public List<int> Valores { get; } = [];

        public void Report(int value) => Valores.Add(value);
    }
}
