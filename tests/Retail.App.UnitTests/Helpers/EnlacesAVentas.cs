using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Retail.App.Services;
using Retail.App.ViewModels.Ventas;
using Retail.App.Views.Pages;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Services;

namespace Retail.App.UnitTests.Helpers;

/// <summary>
/// Ayuda para probar los enlaces que abren la pantalla Ventas desde otra (Caja y Consola fiscal): la navegación recibe una
/// acción que prepara la <see cref="VentasView"/> recién creada, y para ejecutarla hace falta una vista real en el hilo STA.
/// </summary>
internal static class EnlacesAVentas
{
    /// <summary>
    /// Ejecuta <paramref name="configurar"/> sobre una pantalla Ventas nueva (sesión de Gerente, sin datos) y devuelve el
    /// ViewModel resultante, para comprobar cómo quedó preconfigurada.
    /// </summary>
    public static VentasViewModel Aplicar(Action<VentasView> configurar)
    {
        return WpfTestHelper.Run(() =>
        {
            var sesion = Substitute.For<ICurrentUserSession>();
            sesion.EsGerente.Returns(true);
            var viewModel = new VentasViewModel(
                Substitute.For<IVentaConsultaService>(),
                Substitute.For<IFiscalService>(),
                Substitute.For<IVentaService>(),
                Substitute.For<IConfiguracionComercialService>(),
                Substitute.For<IExportadorFacturaPdf>(),
                sesion,
                Substitute.For<IVentaDialogService>(),
                Substitute.For<INavigationService>(),
                TimeProvider.System,
                NullLogger<VentasViewModel>.Instance);

            configurar(new VentasView(viewModel));
            return viewModel;
        });
    }
}
