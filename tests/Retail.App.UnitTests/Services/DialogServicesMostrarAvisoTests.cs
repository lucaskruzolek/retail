using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Retail.App.Services;
using Retail.Application.Interfaces.Services;
using Xunit;

namespace Retail.App.UnitTests.Services;

/// <summary>
/// Cada servicio de diálogo expone <c>MostrarAviso</c> a sus ViewModels y lo delega, sin cambiar nada, en el servicio de
/// avisos flotantes: así los ViewModels no necesitan conocer a <see cref="IAvisoFlotanteService"/>.
/// </summary>
public class DialogServicesMostrarAvisoTests
{
    private static readonly TimeSpan Duracion = TimeSpan.FromSeconds(8);

    public static IEnumerable<object[]> Servicios()
    {
        yield return Caso("Venta", (avisos, tipo) =>
            new VentaDialogService(Substitute.For<IServiceProvider>(), avisos, Substitute.For<IPreferenciasUsuario>()).MostrarAviso("texto", tipo, Duracion));
        yield return Caso("Articulo", (avisos, tipo) =>
            new ArticuloDialogService(avisos: avisos).MostrarAviso("texto", tipo, Duracion));
        yield return Caso("Caja", (avisos, tipo) =>
            new CajaDialogService(avisos).MostrarAviso("texto", tipo, Duracion));
        yield return Caso("Cliente", (avisos, tipo) =>
            new ClienteDialogService(avisos: avisos).MostrarAviso("texto", tipo, Duracion));
        yield return Caso("Usuario", (avisos, tipo) =>
            new UsuarioDialogService(avisos: avisos).MostrarAviso("texto", tipo, Duracion));
        yield return Caso("Proveedor", (avisos, tipo) =>
            new ProveedorDialogService(Substitute.For<IServiceProvider>(), Substitute.For<INavigationService>(), avisos)
                .MostrarAviso("texto", tipo, Duracion));
        yield return Caso("Lista", (avisos, tipo) =>
            new ListaDialogService(
                Substitute.For<IListaService>(),
                Substitute.For<IVentaService>(),
                Substitute.For<ICurrentUserSession>(),
                NullLoggerFactory.Instance,
                avisos,
                Substitute.For<IVentaDialogService>()).MostrarAviso("texto", tipo, Duracion));
        yield return Caso("Presupuesto", (avisos, tipo) =>
            new PresupuestoDialogService(
                Substitute.For<IPresupuestoService>(),
                Substitute.For<IVentaService>(),
                Substitute.For<IClienteService>(),
                Substitute.For<IVentaDialogService>(),
                Substitute.For<ICurrentUserSession>(),
                TimeProvider.System,
                NullLoggerFactory.Instance,
                avisos).MostrarAviso("texto", tipo, Duracion));
    }

    private static object[] Caso(string nombre, Action<IAvisoFlotanteService, TipoAvisoFlotanteEnum> mostrar)
    {
        return [nombre, mostrar];
    }

    [Theory]
    [MemberData(nameof(Servicios))]
    public void MostrarAviso_ConUnAviso_LoDelegaAlServicioDeAvisosFlotantes(
        string servicio,
        Action<IAvisoFlotanteService, TipoAvisoFlotanteEnum> mostrar)
    {
        var avisos = Substitute.For<IAvisoFlotanteService>();

        mostrar(avisos, TipoAvisoFlotanteEnum.Advertencia);

        avisos.Received(1).Mostrar("texto", TipoAvisoFlotanteEnum.Advertencia, Duracion);
        servicio.Should().NotBeNullOrEmpty();
    }
}
