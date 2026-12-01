using System.ComponentModel;
using System.Diagnostics;
using FluentAssertions;
using Retail.Infrastructure.ExternalServices.ArcaSdk;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Fiscal.Sidecar;

/// <summary>
/// Pruebas del Job Object (FE-41) con un proceso real e inocuo (<c>ping</c> largo, sin ventana). Siempre se mata en
/// <c>finally</c> lo que se lanzó, aunque la prueba falle.
/// </summary>
public sealed class TrabajoWindowsTests
{
    [Fact]
    public void TrabajoWindows_AlLiberarse_TerminaElProcesoAsignado()
    {
        using var proceso = IniciarPingLargo();
        try
        {
            var trabajo = new TrabajoWindows();
            trabajo.Asignar(proceso);
            proceso.HasExited.Should().BeFalse("el proceso debe seguir vivo mientras el job exista");

            trabajo.Dispose();

            proceso.WaitForExit(5000).Should().BeTrue("al cerrarse el handle del job Windows mata sus procesos");
        }
        finally
        {
            MatarSiSigueVivo(proceso);
        }
    }

    [Fact]
    public void Asignar_ProcesoYaTerminado_LanzaWin32Exception()
    {
        using var proceso = IniciarPingLargo();
        try
        {
            proceso.Kill();
            proceso.WaitForExit(5000).Should().BeTrue();
            using var trabajo = new TrabajoWindows();

            var accion = () => trabajo.Asignar(proceso);

            accion.Should().Throw<Win32Exception>();
        }
        finally
        {
            MatarSiSigueVivo(proceso);
        }
    }

    [Fact]
    public void Estructura_InformacionExtendida_TieneElTamanoDeWindowsEnX64()
    {
        if (IntPtr.Size != 8)
        {
            return;
        }

        System.Runtime.InteropServices.Marshal.SizeOf<TrabajoWindows.InformacionExtendidaDelTrabajo>().Should().Be(144);
        System.Runtime.InteropServices.Marshal.SizeOf<TrabajoWindows.InformacionBasicaDelTrabajo>().Should().Be(64);
    }

    private static Process IniciarPingLargo()
    {
        var informacion = new ProcessStartInfo("ping", "-n 60 127.0.0.1")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true
        };

        return Process.Start(informacion) ?? throw new InvalidOperationException("No se pudo iniciar ping.");
    }

    private static void MatarSiSigueVivo(Process proceso)
    {
        try
        {
            if (!proceso.HasExited)
            {
                proceso.Kill();
            }
        }
        catch (InvalidOperationException)
        {
            // Ya terminó.
        }
    }
}
