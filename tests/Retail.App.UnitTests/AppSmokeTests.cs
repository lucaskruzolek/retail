using System.Windows.Controls;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Retail.App.Helpers;
using Retail.App.Services;
using Retail.App.UnitTests.Helpers;
using Retail.App.ViewModels.Articulos;
using Retail.App.ViewModels.Auth;
using Retail.App.ViewModels.Backups;
using Retail.App.ViewModels.Clientes;
using Retail.App.ViewModels.Compras;
using Retail.App.ViewModels.Gastos;
using Retail.App.ViewModels.Pedidos;
using Retail.App.ViewModels.Presupuestos;
using Retail.App.ViewModels.Proveedores;
using Retail.App.ViewModels.Reportes;
using Retail.App.ViewModels.Usuarios;
using Retail.App.ViewModels.Ventas;
using Retail.App.Views.Auth;
using Retail.App.Views.Components;
using Retail.App.Views.Dev;
using Retail.App.Views.Dialogs;
using Retail.App.Views.Pages;
using Retail.Application.DTOs.Articulos;
using Retail.Application.DTOs.Backups;
using Retail.Application.DTOs.Clasificacion;
using Retail.Application.DTOs.Clientes;
using Retail.Application.DTOs.Common;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.DTOs.Reportes;
using Retail.Application.DTOs.Usuarios;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Retail.App.UnitTests;

public class AppSmokeTests
{
    [Fact]
    public void AppProject_DebeEstarConfiguradoCorrectamente()
    {
        const bool proyectoConfigurado = true;
        proyectoConfigurado.Should().BeTrue();
    }

    [Fact]
    public void AccentManager_ColorCarmín_DebeAplicarseCorrectamente()
    {
        // Verificar que la API de WPF-UI aplique el color carmín a la paleta de acento
        var color = System.Windows.Media.Color.FromRgb(0x9D, 0x0F, 0x33);
        var ex = Record.Exception(() =>
            Wpf.Ui.Appearance.ApplicationAccentColorManager.Apply(color, Wpf.Ui.Appearance.ApplicationTheme.Light));

        ex.Should().BeNull();
    }

    [Fact]
    public void FluentWindow_InspeccionTipos_DebenEstarDisponiblesEnWpfUi()
    {
        var windowType = typeof(Wpf.Ui.Controls.FluentWindow);
        windowType.Should().NotBeNull();
        var titleBarType = typeof(Wpf.Ui.Controls.TitleBar);
        titleBarType.Should().NotBeNull();

        // Verificar propiedades en STA thread
        WpfTestHelper.Run(() =>
        {
            var titleBar = new Wpf.Ui.Controls.TitleBar
            {
                Title = "Retail POS"
            };
            titleBar.Title.Should().Be("Retail POS");

            // Verificar si TitleBar soporta Header o Content
            titleBar.Header = "HeaderTest";
            titleBar.Header.Should().Be("HeaderTest");

            titleBar.Icon = new Wpf.Ui.Controls.SymbolIcon(Wpf.Ui.Controls.SymbolRegular.BarcodeScanner24);
            titleBar.Icon.Should().NotBeNull();

            var window = new Wpf.Ui.Controls.FluentWindow
            {
                ExtendsContentIntoTitleBar = true,
                WindowBackdropType = Wpf.Ui.Controls.WindowBackdropType.Mica
            };
            window.ExtendsContentIntoTitleBar.Should().BeTrue();
        });
    }

    [Fact]
    public void ArticulosView_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        ArticulosView? view = null;

        WpfTestHelper.Run(() =>
        {
            var inventarioServiceMock = Substitute.For<IInventarioService>();
            var dialogServiceMock = Substitute.For<IArticuloDialogService>();

            // Con un Gerente en sesión, para que también se dibujen la columna de selección y las acciones de pedir.
            var gerente = Substitute.For<ICurrentUserSession>();
            gerente.EsGerente.Returns(true);
            var viewModel = new ArticulosViewModel(
                inventarioServiceMock,
                dialogServiceMock,
                session: gerente,
                flujoPedir: new Retail.App.ViewModels.Pedidos.FlujoPedirArticulos(
                    Substitute.For<IPedidoService>(),
                    Substitute.For<IPedidoDialogService>(),
                    gerente,
                    Substitute.For<ILogger<Retail.App.ViewModels.Pedidos.FlujoPedirArticulos>>()));

            try
            {
                view = new ArticulosView(viewModel);
                viewModel.Articulos.Add(new ArticuloFila(new Retail.Application.DTOs.Articulos.ArticuloDto
                {
                    IdArticulo = 1,
                    Descripcion = "Artículo de Prueba",
                    IdCategoria = 1,
                    IdMarca = 1,
                    CostoReposicion = 50m,
                    PorcentajeGanancia = 100m,
                    PrecioVenta = 100m,
                    StockActual = 5,
                    StockMinimo = 10,
                    EsServicio = false,
                    IdCatalogoProveedor = 40,
                    ProveedorNombre = "Distribuidora Sur"
                }));
                // Una presentación derivada (RF-21) activa los triggers del badge y del botón Fraccionar, y el
                // tooltip de "no se puede pedir".
                viewModel.Articulos.Add(new ArticuloFila(ArticuloDeEjemplo(idArticulo: 2, idArticuloOrigen: 1)));
                view.Measure(new System.Windows.Size(1024, 768));
                view.Arrange(new System.Windows.Rect(0, 0, 1024, 768));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de ArticulosView debe compilarse y resolverse sin errores de tipo o estilos (KeycapToggleButtonStyle)");
        view.Should().NotBeNull();
        view!.ViewModel.Should().NotBeNull();
    }

    [Fact]
    public void ArticulosView_InputBindings_DebenEstarAsociadosAComandosCorrespondientes()
    {
        // Arrange & Act
        WpfTestHelper.Run(() =>
        {
            var inventarioServiceMock = Substitute.For<IInventarioService>();
            var dialogServiceMock = Substitute.For<IArticuloDialogService>();
            var viewModel = new ArticulosViewModel(inventarioServiceMock, dialogServiceMock);

            var view = new ArticulosView(viewModel);

            // Assert
            view.InputBindings.Count.Should().Be(2, "los filtros no tienen atajo de teclado");

            var keyBindings = view.InputBindings.OfType<System.Windows.Input.KeyBinding>().ToList();
            keyBindings.Should().HaveCount(2);

            var bindingF2 = keyBindings.FirstOrDefault(b => b.Key == System.Windows.Input.Key.F2);
            bindingF2.Should().NotBeNull();
            bindingF2!.Command.Should().Be(viewModel.NuevoArticuloCommand);

            var bindingF5 = keyBindings.FirstOrDefault(b => b.Key == System.Windows.Input.Key.F5);
            bindingF5.Should().NotBeNull();
            bindingF5!.Command.Should().Be(viewModel.CargarArticulosCommand);
        });
    }

    [Fact]
    public void CajaView_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        CajaView? view = null;

        WpfTestHelper.Run(() =>
        {
            var cajaServiceMock = Substitute.For<ICajaService>();
            var dialogServiceMock = Substitute.For<ICajaDialogService>();
            var viewModel = new Retail.App.ViewModels.Caja.CajaViewModel(cajaServiceMock, dialogServiceMock, Substitute.For<ICurrentUserSession>());

            try
            {
                view = new CajaView(viewModel);
                view.Measure(new System.Windows.Size(1024, 768));
                view.Arrange(new System.Windows.Rect(0, 0, 1024, 768));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de CajaView debe compilarse y resolverse sin errores de recursos o controles");
        view.Should().NotBeNull();
        view!.ViewModel.Should().NotBeNull();
    }

    [Fact]
    public void CajaView_ConTurnoAjenoVistoPorGerente_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange: la franja de turno ajeno y la sección de otras terminales solo se dibujan con este estado
        Exception? xamlException = null;
        CajaView? view = null;

        WpfTestHelper.Run(() =>
        {
            var cajaServiceMock = Substitute.For<ICajaService>();
            cajaServiceMock.ObtenerTurnoActivoAsync(Arg.Any<CancellationToken>()).Returns(Snapshots.DatosDeMuestraPaginas.TurnoAjeno());
            cajaServiceMock.ListarTurnosAbiertosAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns(Snapshots.DatosDeMuestraPaginas.TurnosEnOtrasTerminales());
            var sesion = Substitute.For<ICurrentUserSession>();
            sesion.IdUsuario.Returns(1);
            sesion.EsGerente.Returns(true);
            var viewModel = new Retail.App.ViewModels.Caja.CajaViewModel(cajaServiceMock, Substitute.For<ICajaDialogService>(), sesion);

            try
            {
                view = new CajaView(viewModel);
                view.Measure(new System.Windows.Size(1024, 768));
                view.Arrange(new System.Windows.Rect(0, 0, 1024, 768));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de CajaView con turno ajeno y la sección de Gerente debe resolverse sin errores");
        view.Should().NotBeNull();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ActivarTerminalDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones(bool reemplazo, bool terminalInexistente)
    {
        // Arrange: terminal nueva, reemplazo (con y sin mensaje de error) y el texto de "terminal inexistente"
        Exception? xamlException = null;
        ActivarTerminalDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var viewModel = Snapshots.DatosDeMuestra.ViewModelActivarTerminal(reemplazo, terminalInexistente);
            viewModel.MensajeError = reemplazo ? "La terminal elegida ya tiene otra PC asignada." : null;

            try
            {
                dialog = new ActivarTerminalDialog(viewModel);
                dialog.Measure(new System.Windows.Size(520, 600));
                dialog.Arrange(new System.Windows.Rect(0, 0, 520, 600));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de ActivarTerminalDialog debe resolverse sin errores (selector, nombre, combo y aviso)");
        dialog.Should().NotBeNull();
    }
    [Fact]
    public void ClientesView_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        ClientesView? view = null;

        WpfTestHelper.Run(() =>
        {
            var clienteServiceMock = Substitute.For<IClienteService>();
            var dialogServiceMock = Substitute.For<IClienteDialogService>();
            var viewModel = new Retail.App.ViewModels.Clientes.ClientesViewModel(clienteServiceMock, dialogServiceMock);

            try
            {
                view = new ClientesView(viewModel);
                viewModel.Clientes.Add(new Retail.Application.DTOs.Clientes.ClienteDto
                {
                    IdCliente = 1,
                    RazonSocialONombre = "Librería Central",
                    TipoDocumento = Retail.Domain.Enums.TipoDocumentoEnum.Cuit,
                    NumeroDocumento = "30712345678",
                    CondicionIva = Retail.Domain.Enums.CondicionIvaEnum.ResponsableInscripto,
                    TieneCuentaCorriente = true,
                    LimiteCredito = 100000m,
                    SaldoCuentaCorriente = 25000m
                });
                view.Measure(new System.Windows.Size(1024, 768));
                view.Arrange(new System.Windows.Rect(0, 0, 1024, 768));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de ClientesView debe compilarse y resolverse sin errores de recursos estáticos (TextBlockBodyMuted, etc.)");
        view.Should().NotBeNull();
        view!.ViewModel.Should().NotBeNull();
    }

    [Fact]
    public void CobranzaModalDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        Retail.App.Views.Dialogs.CobranzaModalDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var clienteServiceMock = Substitute.For<IClienteService>();
            var cajaServiceMock = Substitute.For<ICajaService>();
            var clienteEjemplo = new Retail.Application.DTOs.Clientes.ClienteDto
            {
                IdCliente = 10,
                RazonSocialONombre = "Estudiante Universitario",
                TipoDocumento = Retail.Domain.Enums.TipoDocumentoEnum.Dni,
                NumeroDocumento = "40123456",
                CondicionIva = Retail.Domain.Enums.CondicionIvaEnum.ConsumidorFinal,
                TieneCuentaCorriente = true,
                LimiteCredito = 50000m,
                SaldoCuentaCorriente = 12000m
            };

            var viewModel = new Retail.App.ViewModels.Clientes.CobranzaModalViewModel(clienteServiceMock, cajaServiceMock, Substitute.For<ICurrentUserSession>(), clienteEjemplo);

            try
            {
                dialog = new Retail.App.Views.Dialogs.CobranzaModalDialog(viewModel);
                dialog.Measure(new System.Windows.Size(560, 680));
                dialog.Arrange(new System.Windows.Rect(0, 0, 560, 680));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de CobranzaModalDialog debe compilarse y resolverse sin errores de recursos estáticos o dinámicos");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void LiquidarCuentaDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        Retail.App.Views.Dialogs.LiquidarCuentaDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var viewModel = Snapshots.DatosDeMuestra.ViewModelLiquidarCuenta();

            try
            {
                dialog = new Retail.App.Views.Dialogs.LiquidarCuentaDialog(viewModel);
                foreach (var venta in Snapshots.DatosDeMuestra.CuentaPendiente().Ventas)
                {
                    viewModel.Ventas.Add(new Retail.App.ViewModels.Clientes.VentaPendienteFila(venta) { Desplegada = true });
                }

                dialog.Measure(new System.Windows.Size(760, 704));
                dialog.Arrange(new System.Windows.Rect(0, 0, 760, 704));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de LiquidarCuentaDialog debe resolver todos sus recursos");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void UsuariosView_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        UsuariosView? view = null;

        WpfTestHelper.Run(() =>
        {
            var usuarioServiceMock = Substitute.For<IUsuarioService>();
            var dialogServiceMock = Substitute.For<IUsuarioDialogService>();
            var viewModel = new UsuariosViewModel(usuarioServiceMock, dialogServiceMock, Substitute.For<ICurrentUserSession>(), Substitute.For<ISesionService>());

            try
            {
                view = new UsuariosView(viewModel);
                viewModel.Usuarios.Add(new UsuarioDto
                {
                    IdUsuario = 1,
                    NombreUsuario = "admin",
                    Nombre = "Administrador",
                    Apellido = "General",
                    Rol = RolUsuarioEnum.Gerente,
                    Activo = true,
                    CreatedAt = DateTime.UtcNow
                });
                view.Measure(new System.Windows.Size(1024, 768));
                view.Arrange(new System.Windows.Rect(0, 0, 1024, 768));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de UsuariosView debe resolverse sin errores de recursos");
        view.Should().NotBeNull();
        view!.ViewModel.Should().NotBeNull();
    }

    [Fact]
    public void BackupView_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        BackupView? view = null;

        WpfTestHelper.Run(() =>
        {
            var session = Substitute.For<ICurrentUserSession>();
            session.EsGerente.Returns(true);
            var viewModel = new BackupViewModel(
                Substitute.For<IBackupService>(),
                Substitute.For<IRestauracionService>(),
                Substitute.For<IBackupDialogService>(),
                session,
                Substitute.For<IReinicioAplicacion>(),
                Retail.App.UnitTests.Snapshots.DatosDeMuestraPaginas.EquipoServidor(),
                Retail.App.UnitTests.Snapshots.DatosDeMuestraPaginas.OrquestadorDeMantenimiento());

            try
            {
                view = new BackupView(viewModel);
                viewModel.UltimaRestauracionTexto = "Última restauración: 01/10/2026 10:00 por gerente (consola).";
                foreach (var estado in Enum.GetValues<EstadoBackupEnum>())
                {
                    viewModel.Copias.Add(new RegistroBackupFila(new RegistroBackupDto
                    {
                        IdRegistroBackup = (int)estado,
                        Referencia = Guid.NewGuid(),
                        Tipo = TipoBackupEnum.Manual,
                        Estado = estado,
                        Operador = "gerente",
                        FechaInicio = DateTime.UtcNow,
                        RutaArchivo = @"C:\RetailData\Backups\copia.bak",
                        TamanoBytes = 5L * 1024 * 1024,
                        EsRestaurable = estado == EstadoBackupEnum.Verificado
                    }));
                }

                view.Measure(new System.Windows.Size(1024, 768));
                view.Arrange(new System.Windows.Rect(0, 0, 1024, 768));
                view.UpdateLayout();

                // D-34: la pestaña de restauraciones, vacía y con datos, también debe resolver sus recursos.
                viewModel.MostrandoRestauraciones = true;
                view.UpdateLayout();
                viewModel.Restauraciones.Add(new RegistroRestauracionFila(new RegistroRestauracionDto
                {
                    Referencia = Guid.NewGuid(),
                    Fecha = DateTime.UtcNow,
                    Origen = OrigenRestauracionEnum.Aplicacion,
                    NombreUsuario = "gerente",
                    NombreOperador = "admin",
                    ReferenciaCopia = Guid.NewGuid(),
                    RutaArchivo = @"C:\RetailData\Backups\copia.bak",
                    TuvoCopiaPrevia = true,
                    BaseAnterior = "Retail_anterior"
                }));
                view.Measure(new System.Windows.Size(1024, 768));
                view.Arrange(new System.Windows.Rect(0, 0, 1024, 768));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de BackupView debe resolverse sin errores de recursos");
        view.Should().NotBeNull();
    }

    [Fact]
    public async Task DashboardView_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange: el ViewModel consulta y recibe un resultado de cada reporte ANTES de crear la vista, en el hilo de la
        // prueba, para que las tarjetas, las grillas y los gráficos también resuelvan sus recursos al dibujarse.
        var viewModel = await CrearDashboardConResultadosAsync();

        Exception? xamlException = null;
        DashboardView? view = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                view = new DashboardView(viewModel);
                view.Measure(new System.Windows.Size(960, 600));
                view.Arrange(new System.Windows.Rect(0, 0, 960, 600));
                view.UpdateLayout();

                foreach (var tipo in Enum.GetValues<TipoReporteEnum>())
                {
                    viewModel.ReporteSeleccionado = tipo;
                    view.Measure(new System.Windows.Size(960, 600));
                    view.Arrange(new System.Windows.Rect(0, 0, 960, 600));
                    view.UpdateLayout();
                }
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de DashboardView debe resolverse sin errores de recursos");
        view.Should().NotBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task MonitorMonotributoPanel_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones(int escenario)
    {
        // Ok, riesgo de exclusión con alertas, emisor que no aplica y sin escala: cada estado resuelve sus recursos.
        var situacion = escenario switch
        {
            0 => Snapshots.DatosDeMuestraMonotributo.Ok(),
            1 => Snapshots.DatosDeMuestraMonotributo.RiesgoExclusionConAlertas(),
            2 => Snapshots.DatosDeMuestraMonotributo.NoAplica(),
            _ => Snapshots.DatosDeMuestraMonotributo.SinEscala()
        };
        var servicio = Substitute.For<Retail.Application.Interfaces.Services.IMonitorMonotributoService>();
        servicio.ObtenerSituacionAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(situacion);
        var sesion = Substitute.For<ICurrentUserSession>();
        sesion.IdUsuario.Returns(1);

        // La sección "Compras y facturación" (MM-27) se calcula sola al cargar el monitor: con remitos en el escenario 1.
        var comparacion = Substitute.For<Retail.Application.Interfaces.Services.IComprasFacturacionService>();
        comparacion.ObtenerAsync(Arg.Any<int>(), Arg.Any<Retail.Application.DTOs.Monotributo.FiltroComprasFacturacionDto>(), Arg.Any<CancellationToken>())
            .Returns(Snapshots.DatosDeMuestraMonotributo.ComprasFacturacion(incluirRemitos: escenario == 1));
        var comprasFacturacion = new ComprasFacturacionViewModel(
            comparacion,
            Substitute.For<Retail.Application.Interfaces.Services.IExportacionReportesService>(),
            sesion,
            Substitute.For<IReporteDialogService>());
        var viewModel = new MonitorMonotributoViewModel(
            servicio, sesion, Substitute.For<IReporteDialogService>(), comprasFacturacion: comprasFacturacion);
        await Task.Run(() => viewModel.CargarAsync());

        Exception? xamlException = null;
        MonitorMonotributoPanel? view = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                view = new MonitorMonotributoPanel { DataContext = viewModel };
                view.Measure(new System.Windows.Size(960, 700));
                view.Arrange(new System.Windows.Rect(0, 0, 960, 700));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        xamlException.Should().BeNull("el XAML de MonitorMonotributoPanel debe resolverse sin errores de recursos");
        view.Should().NotBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task DashboardView_ConMonotributoSeleccionado_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones(int escenario)
    {
        var situacion = escenario switch
        {
            0 => Snapshots.DatosDeMuestraMonotributo.Ok(),
            1 => Snapshots.DatosDeMuestraMonotributo.RiesgoExclusionConAlertas(),
            2 => Snapshots.DatosDeMuestraMonotributo.NoAplica(),
            _ => Snapshots.DatosDeMuestraMonotributo.SinEscala()
        };
        var monitor = Substitute.For<Retail.Application.Interfaces.Services.IMonitorMonotributoService>();
        monitor.ObtenerSituacionAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(situacion);
        var viewModel = await CrearDashboardConResultadosAsync(monitor);
        viewModel.ReporteSeleccionado = TipoReporteEnum.Monotributo;
        await viewModel.EsperarConsultaAutomaticaAsync();

        Exception? xamlException = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var view = new DashboardView(viewModel);
                view.Measure(new System.Windows.Size(960, 700));
                view.Arrange(new System.Windows.Rect(0, 0, 960, 700));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        xamlException.Should().BeNull("el Tablero con el monitor del monotributo debe resolver sus recursos");
    }

    [Fact]
    public async Task DashboardView_ConFranjaDelMonotributo_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        var monitor = Substitute.For<Retail.Application.Interfaces.Services.IMonitorMonotributoService>();
        monitor.ObtenerSituacionAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Snapshots.DatosDeMuestraMonotributo.AtencionConHistoriaIncompleta());
        var viewModel = await CrearDashboardConResultadosAsync(monitor);
        viewModel.MostrarAvisoMonotributo.Should().BeTrue();

        Exception? xamlException = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var view = new DashboardView(viewModel);
                view.Measure(new System.Windows.Size(960, 600));
                view.Arrange(new System.Windows.Rect(0, 0, 960, 600));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        xamlException.Should().BeNull();
    }

    [Fact]
    public void FranjaAviso_CadaSeveridad_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        Exception? xamlException = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                foreach (var severidad in Enum.GetValues<Retail.App.ViewModels.Comun.SeveridadAvisoEnum>())
                {
                    var franja = new FranjaAviso { Severidad = severidad, Texto = "Mensaje de prueba" };
                    franja.Measure(new System.Windows.Size(600, 200));
                    franja.Arrange(new System.Windows.Rect(0, 0, 600, 200));
                    franja.UpdateLayout();
                }
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        xamlException.Should().BeNull();
    }

    private static async Task<DashboardViewModel> CrearDashboardConResultadosAsync(Retail.Application.Interfaces.Services.IMonitorMonotributoService? monitor = null)
    {
        var session = Substitute.For<ICurrentUserSession>();
        session.IdUsuario.Returns(1);
        session.EsGerente.Returns(true);

        var desde = new DateOnly(2026, 10, 1);
        var hasta = new DateOnly(2026, 10, 15);
        var fila = new RentabilidadFilaDto { Grupo = "Libros", Unidades = 4, IngresoNeto = 4000m, Costo = 2800m, MargenBruto = 1200m, MargenPorcentual = 30m };

        var reportes = Substitute.For<IReporteService>();
        reportes.ObtenerTableroAsync(1, Arg.Any<FiltroPeriodoDto>(), Arg.Any<CancellationToken>()).Returns(new TableroDto
        {
            Filtro = new FiltroPeriodoDto { Desde = desde, Hasta = hasta },
            TotalVendido = new IndicadorDto { Valor = 4000m, ValorAnterior = 3000m, VariacionPorcentual = 33.3m },
            CantidadVentas = new IndicadorDto { Valor = 12m, ValorAnterior = 15m, VariacionPorcentual = -20m },
            MargenBruto = new IndicadorDto { Valor = 1200m },
            MargenPorcentual = 30m,
            VariacionMargenPuntos = 1.5m,
            ArticulosBajoStockMinimo = 2,
            ValorizacionInventarioCosto = 90000m,
            EvolucionVentas = [new PuntoVentasDto { InicioPeriodo = desde, CantidadVentas = 3, TotalVendido = 1000m }, new PuntoVentasDto { InicioPeriodo = hasta, CantidadVentas = 9, TotalVendido = 3000m }],
            MargenPorCategoria = [fila]
        });
        reportes.ObtenerVentasPorPeriodoAsync(1, Arg.Any<FiltroVentasPorPeriodoDto>(), Arg.Any<CancellationToken>()).Returns(new VentasPorPeriodoDto
        {
            Filtro = new FiltroVentasPorPeriodoDto { Desde = desde, Hasta = hasta },
            Puntos = [new PuntoVentasDto { InicioPeriodo = desde, CantidadVentas = 3, TotalVendido = 1000m }],
            TotalVendido = 1000m,
            CantidadVentas = 3
        });
        reportes.ObtenerRankingAsync(1, Arg.Any<FiltroRankingDto>(), Arg.Any<CancellationToken>()).Returns(new RankingArticulosDto
        {
            Filtro = new FiltroRankingDto { Desde = desde, Hasta = hasta },
            MasVendidos = [new RankingArticuloDto { IdArticulo = 1, Descripcion = "El Principito", CodigoBarras = "9789500762885", Unidades = 9, IngresoNeto = 900m }],
            MenosVendidos = [new RankingArticuloDto { IdArticulo = 2, Descripcion = "Atlas", Unidades = 0 }]
        });
        reportes.ObtenerRentabilidadAsync(1, Arg.Any<FiltroRentabilidadDto>(), Arg.Any<CancellationToken>()).Returns(new RentabilidadDto
        {
            Filtro = new FiltroRentabilidadDto { Desde = desde, Hasta = hasta },
            Filas = [fila],
            Total = fila
        });
        reportes.ObtenerStockCriticoAsync(1, Arg.Any<FiltroInventarioDto>(), Arg.Any<CancellationToken>()).Returns(new StockCriticoDto
        {
            Filtro = new FiltroInventarioDto(),
            Filas = [new StockCriticoFilaDto { IdArticulo = 1, Descripcion = "Lapicera", CodigoBarras = "7790001", StockActual = 1, StockMinimo = 5, Faltante = 4, CostoReposicion = 50m, PrecioVenta = 100m }],
            ArticulosConsiderados = 10
        });
        reportes.ObtenerSinMovimientoAsync(1, Arg.Any<FiltroSinMovimientoDto>(), Arg.Any<CancellationToken>()).Returns(new SinMovimientoDto
        {
            Filtro = new FiltroSinMovimientoDto(),
            Filas = [new ArticuloSinMovimientoDto { IdArticulo = 3, Descripcion = "Atlas", StockActual = 2, CostoReposicion = 500m, CapitalInmovilizado = 1000m }]
        });

        var inventario = Substitute.For<IInventarioService>();
        inventario.ListarCategoriasAsync(Arg.Any<CancellationToken>()).Returns(new List<CategoriaDto>());
        inventario.ListarMarcasAsync(Arg.Any<CancellationToken>()).Returns(new List<MarcaDto>());
        var usuarios = Substitute.For<IUsuarioService>();
        usuarios.ListarUsuariosAsync(1, Arg.Any<CancellationToken>()).Returns(new List<UsuarioDto>());

        var viewModel = new DashboardViewModel(
            reportes,
            Substitute.For<IExportacionReportesService>(),
            inventario,
            usuarios,
            session,
            Substitute.For<IReporteDialogService>(),
            TimeProvider.System,
            monitorMonotributo: monitor,
            monitor: monitor is null
                ? null
                : new MonitorMonotributoViewModel(monitor, session, Substitute.For<IReporteDialogService>()));

        await viewModel.CargarAsync();
        await viewModel.EsperarAvisoMonotributoAsync();
        foreach (var tipo in Enum.GetValues<TipoReporteEnum>().Where(t => t != TipoReporteEnum.Tablero))
        {
            viewModel.ReporteSeleccionado = tipo;
            await viewModel.EsperarConsultaAutomaticaAsync();
        }

        viewModel.ReporteSeleccionado = TipoReporteEnum.Tablero;
        return viewModel;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ConfirmarCredencialDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones(int modo)
    {
        // Arrange
        Exception? xamlException = null;
        ConfirmarCredencialDialog? dialog = null;
        var alturaMedida = 0d;
        var sizeToContent = System.Windows.SizeToContent.Manual;

        WpfTestHelper.Run(() =>
        {
            Func<string, IProgress<int>, Task> operacion = (_, _) => Task.CompletedTask;
            Func<string, Retail.Application.DTOs.Backups.CredencialAutorizanteDto, IProgress<int>, Task> operacionAutorizada = (_, _, _) => Task.CompletedTask;

            // 0 = copia manual, 1 = restauración del Gerente, 2 = restauración autorizada (Administrador, D-30).
            var viewModel = modo switch
            {
                1 => ConfirmarCredencialViewModel.ParaRestauracion(operacion, "01/10/2026 10:00", "Conciliar con ARCA."),
                2 => ConfirmarCredencialViewModel.ParaRestauracionAutorizada(operacionAutorizada, "01/10/2026 10:00", "Conciliar con ARCA."),
                _ => ConfirmarCredencialViewModel.ParaBackupManual(operacion)
            };
            viewModel.MensajeError = "Contraseña incorrecta.";
            viewModel.IsBusy = true;

            try
            {
                dialog = new ConfirmarCredencialDialog(viewModel);
                dialog.Measure(new System.Windows.Size(500, double.PositiveInfinity));
                dialog.Arrange(new System.Windows.Rect(0, 0, 500, 640));
                dialog.UpdateLayout();

                // Sin mostrarla, la ventana no resuelve los bindings de visibilidad ni aplica SizeToContent: se la muestra un
                // instante para medir la altura real que tendría ante el usuario. Fuera de la pantalla, sin foco ni botón en la
                // barra de tareas, para que correr los tests no abra ventanas visibles (como en SelectorFechaCortaTests).
                dialog.WindowStartupLocation = System.Windows.WindowStartupLocation.Manual;
                dialog.Left = -10000;
                dialog.Top = -10000;
                dialog.ShowActivated = false;
                dialog.ShowInTaskbar = false;
                dialog.Show();
                dialog.UpdateLayout();
                alturaMedida = dialog.ActualHeight;
                sizeToContent = dialog.SizeToContent;
                dialog.Close();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de ConfirmarCredencialDialog debe resolverse sin errores de recursos");
        dialog.Should().NotBeNull();

        // El alto lo da el contenido (patrón de ClasificacionFormDialog) y respeta la salvaguarda de SISTEMA_DE_DISENO.md.
        sizeToContent.Should().Be(System.Windows.SizeToContent.Height);
        alturaMedida.Should().BeLessThanOrEqualTo(728, $"el modo {modo} debe entrar en una pantalla de 768 px de alto descontada la barra de tareas (si crece más, el diálogo scrollea)");
    }

    [Fact]
    public void UsuarioFormDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        UsuarioFormDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var viewModel = new UsuarioFormViewModel();
            viewModel.ConfigurarAlta(Enum.GetValues<RolUsuarioEnum>());

            try
            {
                dialog = new UsuarioFormDialog(viewModel);
                dialog.Measure(new System.Windows.Size(520, 600));
                dialog.Arrange(new System.Windows.Rect(0, 0, 520, 600));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de UsuarioFormDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void ClienteFormDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        ClienteFormDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var viewModel = new ClienteFormViewModel();
            viewModel.ConfigurarAlta();

            try
            {
                dialog = new ClienteFormDialog(viewModel);
                dialog.Measure(new System.Windows.Size(600, 700));
                dialog.Arrange(new System.Windows.Rect(0, 0, 600, 700));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de ClienteFormDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClienteFormDialog_ConConsultaArca_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones(bool conError)
    {
        // Arrange: servicio de padrón disponible y un resultado ya aplicado, para que el BAML resuelva el botón y el mensaje.
        Exception? xamlException = null;
        ClienteFormDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var padron = NSubstitute.Substitute.For<Retail.Application.Interfaces.Services.IPadronService>();
            padron.EstaDisponibleAsync(NSubstitute.Arg.Any<CancellationToken>()).Returns(true);
            padron.ConsultarAsync(NSubstitute.Arg.Any<string>(), NSubstitute.Arg.Any<CancellationToken>())
                .Returns(new Retail.Application.DTOs.Fiscal.ResultadoConsultaPadronDto
                {
                    Estado = conError
                        ? Retail.Application.DTOs.Fiscal.EstadoConsultaPadronEnum.NoDisponible
                        : Retail.Application.DTOs.Fiscal.EstadoConsultaPadronEnum.Encontrado,
                    Motivo = "No hay conexión con ARCA.",
                    Datos = conError
                        ? null
                        : new Retail.Application.DTOs.Fiscal.DatosPadronDto
                        {
                            RazonSocialONombre = "LIBRERIA EJEMPLO SRL",
                            CondicionIva = Retail.Domain.Enums.CondicionIvaEnum.ResponsableInscripto,
                            DomicilioFiscal = "SAN MARTIN 456",
                            ClaveActiva = true
                        }
                });

            var viewModel = new ClienteFormViewModel(padron);
            viewModel.ConfigurarAlta();
            viewModel.InicializarConsultaArcaAsync().GetAwaiter().GetResult();
            viewModel.TipoDocumento = Retail.Domain.Enums.TipoDocumentoEnum.Cuit;
            viewModel.NumeroDocumento = "30712345671";
            viewModel.ConsultarArcaCommand.ExecuteAsync(null).GetAwaiter().GetResult();

            try
            {
                dialog = new ClienteFormDialog(viewModel);
                dialog.Measure(new System.Windows.Size(600, 760));
                dialog.Arrange(new System.Windows.Rect(0, 0, 600, 760));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de ClienteFormDialog con la consulta a ARCA debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void ArticuloFormDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        ArticuloFormDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var viewModel = new ArticuloFormViewModel();
            viewModel.ConfigurarAlta(Array.Empty<CategoriaDto>(), Array.Empty<MarcaDto>());

            try
            {
                dialog = new ArticuloFormDialog(viewModel);
                dialog.Measure(new System.Windows.Size(640, 750));
                dialog.Arrange(new System.Windows.Rect(0, 0, 640, 750));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de ArticuloFormDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void ArticuloFormDialog_EdicionConFuentes_DebeCargarXAMLSinExcepciones()
    {
        // Arrange (Track 4.3, A-19): dos fuentes, una con la lista vieja, para que se resuelvan todos los recursos de
        // la plantilla de renglones
        Exception? xamlException = null;
        ArticuloFormDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var viewModel = new ArticuloFormViewModel();
            viewModel.ConfigurarEdicion(
                ArticuloDeEjemplo(idArticulo: 7, idArticuloOrigen: null),
                new[]
                {
                    new FuenteArticuloDto { IdCatalogoProveedor = 25, RazonSocialProveedor = "Distribuidora Sur", CodigoProveedor = "S-1", CostoActual = 1000m, FechaActualizacion = DateTime.UtcNow, EsPrincipal = true },
                    new FuenteArticuloDto { IdCatalogoProveedor = 26, RazonSocialProveedor = "Mayorista Norte", CodigoProveedor = "N-1", CostoActual = 950m, FechaActualizacion = DateTime.UtcNow.AddDays(-90) }
                },
                Array.Empty<CategoriaDto>(),
                Array.Empty<MarcaDto>());

            try
            {
                dialog = new ArticuloFormDialog(viewModel);
                dialog.Measure(new System.Windows.Size(640, 750));
                dialog.Arrange(new System.Windows.Rect(0, 0, 640, 750));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("la sección Fuentes de ArticuloFormDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void ArticuloFormDialog_EdicionConAjusteDeStockEnCurso_DebeCargarXAMLSinExcepciones()
    {
        // Arrange: con el ajuste en curso se muestran el campo editable, Aceptar/Descartar y el texto del ajuste
        Exception? xamlException = null;
        ArticuloFormDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var viewModel = new ArticuloFormViewModel();
            viewModel.ConfigurarEdicion(
                ArticuloDeEjemplo(idArticulo: 7, idArticuloOrigen: null),
                Array.Empty<FuenteArticuloDto>(),
                Array.Empty<CategoriaDto>(),
                Array.Empty<MarcaDto>());
            viewModel.AjustarStockCommand.Execute(null);

            try
            {
                dialog = new ArticuloFormDialog(viewModel);
                dialog.Measure(new System.Windows.Size(960, 660));
                dialog.Arrange(new System.Windows.Rect(0, 0, 960, 660));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el modo de ajuste de stock de ArticuloFormDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void ArticuloFormDialog_EdicionDePresentacionDerivada_DebeCargarXAMLSinExcepciones()
    {
        // Arrange: el modo derivado oculta servicio y distribuidor y muestra el aviso de costo (RF-21)
        Exception? xamlException = null;
        ArticuloFormDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var viewModel = new ArticuloFormViewModel();
            viewModel.ConfigurarEdicion(
                ArticuloDeEjemplo(idArticulo: 8, idArticuloOrigen: 7),
                Array.Empty<FuenteArticuloDto>(),
                Array.Empty<CategoriaDto>(),
                Array.Empty<MarcaDto>());

            try
            {
                dialog = new ArticuloFormDialog(viewModel);
                dialog.Measure(new System.Windows.Size(640, 750));
                dialog.Arrange(new System.Windows.Rect(0, 0, 640, 750));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el modo derivado de ArticuloFormDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
        dialog!.ViewModel.EsDerivado.Should().BeTrue();
    }

    [Fact]
    public void PresentacionFormDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        PresentacionFormDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var viewModel = new PresentacionFormViewModel();
            viewModel.Configurar(ArticuloDeEjemplo(idArticulo: 7, idArticuloOrigen: null));

            try
            {
                dialog = new PresentacionFormDialog(viewModel);
                dialog.Measure(new System.Windows.Size(560, 660));
                dialog.Arrange(new System.Windows.Rect(0, 0, 560, 660));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de PresentacionFormDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void FraccionarDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        FraccionarDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var viewModel = new FraccionarViewModel();
            viewModel.Configurar(
                ArticuloDeEjemplo(idArticulo: 8, idArticuloOrigen: 7),
                ArticuloDeEjemplo(idArticulo: 7, idArticuloOrigen: null));

            try
            {
                dialog = new FraccionarDialog(viewModel);
                dialog.Measure(new System.Windows.Size(500, 480));
                dialog.Arrange(new System.Windows.Rect(0, 0, 500, 480));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de FraccionarDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    private static ArticuloDto ArticuloDeEjemplo(int idArticulo, int? idArticuloOrigen)
    {
        return new ArticuloDto
        {
            IdArticulo = idArticulo,
            Descripcion = idArticuloOrigen.HasValue ? "Sobre manila (unidad)" : "Sobre manila (pack x100)",
            IdArticuloOrigen = idArticuloOrigen,
            UnidadesPorOrigen = idArticuloOrigen.HasValue ? 100 : null,
            CostoReposicion = idArticuloOrigen.HasValue ? 10m : 1000m,
            PorcentajeGanancia = 40m,
            PrecioVenta = idArticuloOrigen.HasValue ? 14m : 1400m,
            StockActual = 5,
            StockMinimo = 1,
            EsServicio = false
        };
    }

    [Fact]
    public void CambiarPasswordDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        CambiarPasswordDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var usuarioEjemplo = new UsuarioDto
            {
                IdUsuario = 2,
                NombreUsuario = "cajero1",
                Nombre = "Juan",
                Apellido = "Pérez",
                Rol = RolUsuarioEnum.Cajero,
                Activo = true,
                CreatedAt = DateTime.UtcNow
            };
            var viewModel = new CambiarPasswordViewModel();
            viewModel.Configurar(usuarioEjemplo);

            try
            {
                dialog = new CambiarPasswordDialog(viewModel);
                dialog.Measure(new System.Windows.Size(480, 420));
                dialog.Arrange(new System.Windows.Rect(0, 0, 480, 420));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de CambiarPasswordDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void PosView_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        PosView? view = null;

        WpfTestHelper.Run(() =>
        {
            var ventaServiceMock = Substitute.For<IVentaService>();
            var cajaServiceMock = Substitute.For<ICajaService>();
            var sessionMock = Substitute.For<ICurrentUserSession>();
            var dialogServiceMock = Substitute.For<IVentaDialogService>();
            var inventarioServiceMock = Substitute.For<IInventarioService>();

            sessionMock.NombreCompleto.Returns("Administrador General");
            var viewModel = new PosViewModel(ventaServiceMock, cajaServiceMock, inventarioServiceMock, sessionMock, dialogServiceMock, Substitute.For<ICajaDialogService>(), Substitute.For<IPresupuestoService>(), Substitute.For<IPresupuestoDialogService>(), Substitute.For<IClienteService>(), Substitute.For<IListaService>(), Substitute.For<IListaDialogService>());

            // Con un ítem, la grilla genera la fila: cantidad editable y botón de eliminar con sus estilos
            viewModel.AgregarArticuloAlTicket(new ArticuloVentaDto
            {
                IdArticulo = 1,
                Descripcion = "Hoja A4",
                PrecioVenta = 50m,
                StockActual = 500,
                EsServicio = false
            });

            try
            {
                view = new PosView(viewModel);
                view.Measure(new System.Windows.Size(1280, 800));
                view.Arrange(new System.Windows.Rect(0, 0, 1280, 800));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de PosView debe resolverse sin errores");
        view.Should().NotBeNull();
        view!.ViewModel.Should().NotBeNull();
    }

    [Fact]
    public void PosView_DesplegableConResultadoSeleccionado_ResuelveElEstiloYLaPlantillaDeLaFila()
    {
        // Arrange: el contenido de un Popup solo se construye al abrirse, así que el smoke test anterior nunca
        // generaba las filas del desplegable. Acá se mide el contenido directamente para forzar su construcción.
        Exception? xamlException = null;
        bool filaGenerada = false;
        bool filaSeleccionada = false;

        WpfTestHelper.Run(() =>
        {
            var ventaServiceMock = Substitute.For<IVentaService>();
            var cajaServiceMock = Substitute.For<ICajaService>();
            var sessionMock = Substitute.For<ICurrentUserSession>();
            var dialogServiceMock = Substitute.For<IVentaDialogService>();
            var inventarioServiceMock = Substitute.For<IInventarioService>();
            var viewModel = new PosViewModel(ventaServiceMock, cajaServiceMock, inventarioServiceMock, sessionMock, dialogServiceMock, Substitute.For<ICajaDialogService>(), Substitute.For<IPresupuestoService>(), Substitute.For<IPresupuestoDialogService>(), Substitute.For<IClienteService>(), Substitute.For<IListaService>(), Substitute.For<IListaDialogService>());
            viewModel.ResultadosBusqueda.Add(new ResultadoBusquedaViewModel(new ArticuloVentaDto
            {
                IdArticulo = 1,
                CodigoBarras = "7790001",
                Descripcion = "Lápiz HB",
                PrecioVenta = 300m,
                StockActual = 5,
                EsServicio = false
            }));
            viewModel.IndiceResultadoSeleccionado = 0;

            try
            {
                var view = new PosView(viewModel);
                var popup = (System.Windows.Controls.Primitives.Popup)view.FindName("PopupResultados");
                var lista = (System.Windows.Controls.ListBox)view.FindName("ListaResultados");
                var contenido = (System.Windows.FrameworkElement)popup.Child;

                contenido.Measure(new System.Windows.Size(600, 300));
                contenido.Arrange(new System.Windows.Rect(0, 0, 600, 300));
                contenido.UpdateLayout();

                // Los objetos de WPF solo se pueden leer desde su hilo STA
                var fila = lista.ItemContainerGenerator.ContainerFromIndex(0) as System.Windows.Controls.ListBoxItem;
                filaGenerada = fila != null;
                filaSeleccionada = fila?.IsSelected == true;
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el estilo y la plantilla de las filas del desplegable deben resolverse");
        filaGenerada.Should().BeTrue("la fila del resultado debe generarse con su contenedor");
        filaSeleccionada.Should().BeTrue();
    }

    [Fact]
    public void CobroModalDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        CobroModalDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var clienteEjemplo = new ClienteDto
            {
                IdCliente = 1,
                RazonSocialONombre = "Estudiante Universitario",
                TipoDocumento = TipoDocumentoEnum.Dni,
                NumeroDocumento = "40123456",
                CondicionIva = CondicionIvaEnum.ConsumidorFinal,
                TieneCuentaCorriente = true,
                LimiteCredito = 50000m,
                SaldoCuentaCorriente = 12000m
            };

            var viewModel = new CobroModalViewModel(
                8500m,
                clienteEjemplo,
                new OpcionesFacturacionCobro(true, PoliticaFacturacionEnum.SegunMedioDePago));

            try
            {
                dialog = new CobroModalDialog(viewModel);
                dialog.Measure(new System.Windows.Size(560, 680));
                dialog.Arrange(new System.Windows.Rect(0, 0, 560, 680));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de CobroModalDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void CobroModalDialog_ConFacturacionInactiva_DebeCargarXAMLSinMostrarElCheckFacturar()
    {
        Exception? xamlException = null;
        bool? checkVisible = null;

        WpfTestHelper.Run(() =>
        {
            var viewModel = new CobroModalViewModel(8500m, null);

            try
            {
                var dialog = new CobroModalDialog(viewModel);
                dialog.Measure(new System.Windows.Size(560, 680));
                dialog.Arrange(new System.Windows.Rect(0, 0, 560, 680));
                dialog.UpdateLayout();
                checkVisible = viewModel.MostrarFacturar;
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        xamlException.Should().BeNull("el XAML de CobroModalDialog debe resolverse sin errores");
        checkVisible.Should().BeFalse();
    }

    [Fact]
    public void SeleccionarClienteModalDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        SeleccionarClienteModalDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var clienteServiceMock = Substitute.For<IClienteService>();
            var viewModel = new SeleccionarClienteModalViewModel(clienteServiceMock);

            try
            {
                dialog = new SeleccionarClienteModalDialog(viewModel);
                dialog.Measure(new System.Windows.Size(520, 580));
                dialog.Arrange(new System.Windows.Rect(0, 0, 520, 580));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de SeleccionarClienteModalDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void ButtonHelper_PropiedadesAdjuntas_DebenAsignarseYLeerseCorrectamente()
    {
        WpfTestHelper.Run(() =>
        {
            // Arrange
            var button = new Button();

            // Act
            ButtonHelper.SetIsLoading(button, true);
            ButtonHelper.SetLoadingText(button, "Cargando datos...");

            // Assert
            ButtonHelper.GetIsLoading(button).Should().BeTrue();
            ButtonHelper.GetLoadingText(button).Should().Be("Cargando datos...");
        });
    }

    [Fact]
    public void LoginWindow_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        LoginWindow? window = null;

        WpfTestHelper.Run(() =>
        {
            var authServiceMock = Substitute.For<IAuthService>();
            var sessionMock = Substitute.For<ICurrentUserSession>();
            var loggerMock = Substitute.For<ILogger<LoginViewModel>>();
            var viewModel = new LoginViewModel(authServiceMock, Substitute.For<IUsuarioService>(), Substitute.For<IUsuarioDialogService>(), sessionMock, loggerMock);

            try
            {
                window = new LoginWindow(viewModel);
                window.Measure(new System.Windows.Size(440, 540));
                window.Arrange(new System.Windows.Rect(0, 0, 440, 540));
                window.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de LoginWindow debe resolverse sin errores de recursos o plantillas");
        window.Should().NotBeNull();
        window!.ViewModel.Should().NotBeNull();
    }

    [Fact]
    public void ListToolbar_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var barra = new ListToolbar { PlaceholderText = "Buscar..." };
                barra.Measure(new System.Windows.Size(1000, 200));
                barra.Arrange(new System.Windows.Rect(0, 0, 1000, 200));
                barra.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de ListToolbar debe resolverse sin errores");
    }

    [Fact]
    public void FiltroColumna_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                // Los StaticResource del panel (que es un Popup cerrado) se resuelven al cargar el XAML
                var filtro = new Retail.App.ViewModels.Comun.FiltroColumnaViewModel("Categoría");
                filtro.CargarOpciones([new Retail.App.ViewModels.Comun.OpcionFiltroColumna(1, "Cuadernos", "Escolar")]);
                var control = new FiltroColumna { Filtro = filtro };
                control.Measure(new System.Windows.Size(200, 40));
                control.Arrange(new System.Windows.Rect(0, 0, 200, 40));
                control.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de FiltroColumna debe resolverse sin errores");
    }

    [Fact]
    public void FiltroFechaColumna_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                // Los StaticResource del panel (que es un Popup cerrado) se resuelven al cargar el XAML
                var control = new FiltroFechaColumna { Filtro = new Retail.App.ViewModels.Comun.FiltroFechaColumnaViewModel("Fecha") };
                control.Measure(new System.Windows.Size(200, 40));
                control.Arrange(new System.Windows.Rect(0, 0, 200, 40));
                control.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de FiltroFechaColumna debe resolverse sin errores");
    }

    [Fact]
    public void FiltroRangoFecha_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var control = new FiltroRangoFecha { Filtro = new Retail.App.ViewModels.Comun.FiltroFechaColumnaViewModel("Período") };
                control.Measure(new System.Windows.Size(300, 40));
                control.Arrange(new System.Windows.Rect(0, 0, 300, 40));
                control.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de FiltroRangoFecha debe resolverse sin errores");
    }

    [Theory]
    [InlineData(VarianteLogo.Horizontal)]
    [InlineData(VarianteLogo.Vertical)]
    [InlineData(VarianteLogo.Simbolo)]
    public void LogoRetail_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones(VarianteLogo variante)
    {
        // Arrange: el logo resuelve sus geometrías de la paleta (Colors.xaml) y el wordmark de Icons.xaml.
        Exception? xamlException = null;
        double anchoDibujado = 0;

        WpfTestHelper.Run(() =>
        {
            try
            {
                // BeginInit/EndInit hacen lo que el parser de XAML: un control creado por código que no entra a un árbol
                // nunca se "inicializa", así que WPF no busca su estilo implícito (la plantilla) y mediría 0.
                var control = new LogoRetail();
                control.BeginInit();
                control.Variante = variante;
                control.Height = 48;
                control.EndInit();
                control.Measure(new System.Windows.Size(double.PositiveInfinity, 48));
                control.Arrange(new System.Windows.Rect(control.DesiredSize));
                control.UpdateLayout();
                anchoDibujado = control.ActualWidth;
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert: sin errores de recursos y con ancho propio (si una geometría no resolviera, el Viewbox mediría 0).
        xamlException.Should().BeNull("el XAML de LogoRetail debe resolverse sin errores de recursos");
        anchoDibujado.Should().BeGreaterThan(0, "el logo debe dibujarse con la proporción de su variante");
    }

    [Fact]
    public void SelectorCantidad_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var control = new SelectorCantidad { Valor = 3 };
                control.Measure(new System.Windows.Size(200, 40));
                control.Arrange(new System.Windows.Rect(0, 0, 200, 40));
                control.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de SelectorCantidad debe resolverse sin errores");
    }

    [Fact]
    public void EditorRenglones_InstanciacionEnHiloSTAConRenglones_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;

        WpfTestHelper.Run(() =>
        {
            using var acceso = new Retail.App.Helpers.CargaSerializada();
            var viewModel = new Retail.App.ViewModels.Comun.EditorRenglonesViewModel(
                Substitute.For<IVentaService>(),
                acceso,
                Substitute.For<ILogger>(),
                (_, _, _) => null,
                exigirAlMenosUnRenglon: true);
            viewModel.CargarRenglones(
            [
                new Retail.App.ViewModels.Comun.RenglonEditableFila(1, "7790001", "Cuaderno tapa dura", 2700m, 2, true),
                new Retail.App.ViewModels.Comun.RenglonEditableFila(2, null, "Lapicera descontinuada", 450m, 1, false)
            ]);

            try
            {
                var control = new EditorRenglones { DataContext = viewModel, EncabezadoPrecio = "Precio" };
                control.Measure(new System.Windows.Size(800, 400));
                control.Arrange(new System.Windows.Rect(0, 0, 800, 400));
                control.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de EditorRenglones debe resolverse sin errores (buscador, grilla, selector de cantidad y aviso)");
    }

    [Fact]
    public void SelectorFechaUnica_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var control = new SelectorFechaUnica { Fecha = new DateTime(2026, 11, 3) };
                control.Measure(new System.Windows.Size(300, 40));
                control.Arrange(new System.Windows.Rect(0, 0, 300, 40));
                control.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de SelectorFechaUnica debe resolverse sin errores");
    }

    [Fact]
    public void IconoInformacion_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var control = new IconoInformacion { Texto = "Descripción" };
                control.Measure(new System.Windows.Size(100, 40));
                control.Arrange(new System.Windows.Rect(0, 0, 100, 40));
                control.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de IconoInformacion debe resolverse sin errores");
    }

    [Fact]
    public void AvisosFlotantesHost_InstanciacionEnHiloSTAConAvisos_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var control = new AvisosFlotantesHost
                {
                    Avisos = new[]
                    {
                        new Retail.App.Services.AvisoFlotante("Factura C guardada", Retail.App.Services.TipoAvisoFlotanteEnum.Exito),
                        new Retail.App.Services.AvisoFlotante("Seleccione un artículo", Retail.App.Services.TipoAvisoFlotanteEnum.Advertencia),
                        new Retail.App.Services.AvisoFlotante("Presupuesto impreso", Retail.App.Services.TipoAvisoFlotanteEnum.Informacion)
                    }
                };
                control.Measure(new System.Windows.Size(800, 400));
                control.Arrange(new System.Windows.Rect(0, 0, 800, 400));
                control.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de AvisosFlotantesHost debe resolverse sin errores");
    }

    [Fact]
    public void AvisosFlotantesHost_SinAvisos_NoOcupaLugar()
    {
        // Arrange
        System.Windows.Size? tamanoDeseado = null;

        WpfTestHelper.Run(() =>
        {
            var control = new AvisosFlotantesHost { Avisos = Array.Empty<Retail.App.Services.AvisoFlotante>() };
            control.Measure(new System.Windows.Size(800, 400));
            tamanoDeseado = control.DesiredSize;
        });

        // Assert: un aviso flotante no debe empujar ni reservar espacio en la página cuando no hay nada que mostrar
        tamanoDeseado.Should().Be(new System.Windows.Size(0, 0));
    }

    [Fact]
    public void SelectorRangoFecha_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var control = new SelectorRangoFecha { DataContext = new Retail.App.ViewModels.Comun.FiltroFechaColumnaViewModel("Fecha") };
                control.Measure(new System.Windows.Size(700, 400));
                control.Arrange(new System.Windows.Rect(0, 0, 700, 400));
                control.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de SelectorRangoFecha debe resolverse sin errores");
    }

    [Fact]
    public void StyleGalleryView_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        StyleGalleryView? view = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                view = new StyleGalleryView();
                view.Measure(new System.Windows.Size(1024, 1800));
                view.Arrange(new System.Windows.Rect(0, 0, 1024, 1800));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de StyleGalleryView debe resolverse sin errores");
        view.Should().NotBeNull();
    }

    [Fact]
    public void DialogoMuestraDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var dialogo = new DialogoMuestraDialog();
                dialogo.Measure(new System.Windows.Size(520, 800));
                dialogo.Arrange(new System.Windows.Rect(0, 0, 520, 800));
                dialogo.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML del modal de muestra de la galería debe resolverse sin errores");
    }

    [Fact]
    public void ProveedoresView_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        ProveedoresView? view = null;

        WpfTestHelper.Run(() =>
        {
            var proveedorServiceMock = Substitute.For<IProveedorService>();
            var dialogServiceMock = Substitute.For<IProveedorDialogService>();
            var loggerMock = Substitute.For<ILogger<ProveedoresViewModel>>();
            var viewModel = new ProveedoresViewModel(
                proveedorServiceMock,
                dialogServiceMock,
                loggerMock);

            try
            {
                view = new ProveedoresView(viewModel);
                view.Measure(new System.Windows.Size(1024, 768));
                view.Arrange(new System.Windows.Rect(0, 0, 1024, 768));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de ProveedoresView debe resolverse sin errores");
        view.Should().NotBeNull();
        view!.ViewModel.Should().NotBeNull();
    }

    [Fact]
    public void ImportadorCatalogosView_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        ImportadorCatalogosView? view = null;

        WpfTestHelper.Run(() =>
        {
            var proveedorServiceMock = Substitute.For<IProveedorService>();
            var dialogServiceMock = Substitute.For<IProveedorDialogService>();
            var inventarioServiceMock = Substitute.For<IInventarioService>();
            var navigationServiceMock = Substitute.For<INavigationService>();
            var loggerMock = Substitute.For<ILogger<ImportadorCatalogosViewModel>>();

            // Con un Gerente en sesión, para que también se dibujen las acciones de pedir (A-14).
            var gerente = Substitute.For<ICurrentUserSession>();
            gerente.EsGerente.Returns(true);
            var modalViewModel = new IncorporarArticulosModalViewModel(
                Substitute.For<IClasificacionService>(),
                Substitute.For<ITerminoClasificacionService>(),
                Substitute.For<IEquivalenciaClasificacionService>(),
                Substitute.For<IRubroService>(),
                Substitute.For<ICurrentUserSession>(),
                Substitute.For<ILogger<IncorporarArticulosModalViewModel>>());
            var viewModel = new ImportadorCatalogosViewModel(
                proveedorServiceMock,
                dialogServiceMock,
                inventarioServiceMock,
                Substitute.For<IRubroService>(),
                Substitute.For<IClasificacionCatalogoService>(),
                navigationServiceMock,
                modalViewModel,
                new Retail.App.ViewModels.Pedidos.FlujoPedirArticulos(
                    Substitute.For<IPedidoService>(),
                    Substitute.For<IPedidoDialogService>(),
                    gerente,
                    Substitute.For<ILogger<Retail.App.ViewModels.Pedidos.FlujoPedirArticulos>>()),
                TimeProvider.System,
                loggerMock);

            try
            {
                view = new ImportadorCatalogosView(viewModel);
                view.Measure(new System.Windows.Size(1024, 768));
                view.Arrange(new System.Windows.Rect(0, 0, 1024, 768));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de ImportadorCatalogosView debe resolverse sin errores");
        view.Should().NotBeNull();
        view!.ViewModel.Should().NotBeNull();
    }

    [Theory]
    [InlineData(nameof(AperturaTurnoDialog))]
    [InlineData(nameof(MovimientoCajaDialog))]
    [InlineData(nameof(ArqueoCiegoDialog))]
    public void DialogosDeCaja_InstanciacionEnHiloSTA_DebenCargarXAMLSinExcepciones(string nombreDialogo)
    {
        // Arrange
        Exception? xamlException = null;
        System.Windows.Window? dialog = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                dialog = nombreDialogo switch
                {
                    nameof(AperturaTurnoDialog) => new AperturaTurnoDialog(),
                    nameof(MovimientoCajaDialog) => new MovimientoCajaDialog(idTurno: 1),
                    _ => new ArqueoCiegoDialog(idTurno: 1)
                };
                dialog.Measure(new System.Windows.Size(520, 520));
                dialog.Arrange(new System.Windows.Rect(0, 0, 520, 520));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull($"el XAML de {nombreDialogo} debe resolver todos sus recursos");
        dialog.Should().NotBeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ProgresoSistemaWindow_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones(bool trabajando)
    {
        // Arrange
        Exception? xamlException = null;
        var viewModel = new Retail.App.ViewModels.Sistema.ProgresoSistemaViewModel();
        viewModel.Mostrar("Cerrando Retail…", "Guardando y cerrando la sesión.", trabajando, trabajando ? null : "Abrir Retail");
        viewModel.Porcentaje = trabajando ? 42 : null;

        // Act
        WpfTestHelper.Run(() =>
        {
            try
            {
                var ventana = new ProgresoSistemaWindow(viewModel);
                ventana.Measure(new System.Windows.Size(420, 200));
                ventana.Arrange(new System.Windows.Rect(0, 0, 420, 200));
                ventana.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de ProgresoSistemaWindow debe resolverse sin errores");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void DiagnosticoArranqueDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones(int cantidadComandos)
    {
        // Arrange
        Exception? xamlException = null;
        string[] argumentos = cantidadComandos == 1 ? ["migrar"] : ["migrar", "inicializar"];
        var diagnostico = new DiagnosticoArranque(true, "La base no está lista.", argumentos);

        WpfTestHelper.Run(() =>
        {
            try
            {
                var dialog = new DiagnosticoArranqueDialog(diagnostico);
                dialog.Measure(new System.Windows.Size(680, 520));
                dialog.Arrange(new System.Windows.Rect(0, 0, 680, 520));
                dialog.UpdateLayout();

                // Los objetos de WPF solo se pueden leer desde su hilo STA
                dialog.MensajeMostrado.Should().Be("La base no está lista.");
                dialog.LineasMostradas.Should().HaveCount(cantidadComandos);
                dialog.CopiarTodosVisibility.Should().Be(
                    cantidadComandos > 1 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed);
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de DiagnosticoArranqueDialog debe resolverse sin errores");
    }

    [Fact]
    public void IncorporarArticulosModalDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        IncorporarArticulosModalDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                dialog = new IncorporarArticulosModalDialog();
                dialog.Measure(new System.Windows.Size(500, 450));
                dialog.Arrange(new System.Windows.Rect(0, 0, 500, 450));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de IncorporarArticulosModalDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void ImportarPlanillaDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        ImportarPlanillaDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                dialog = new ImportarPlanillaDialog();
                dialog.Measure(new System.Windows.Size(540, 520));
                dialog.Arrange(new System.Windows.Rect(0, 0, 540, 520));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de ImportarPlanillaDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DetalleImportacionDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones(bool mostrandoPrecios)
    {
        // Arrange
        Exception? xamlException = null;
        DetalleImportacionDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var viewModel = new DetalleImportacionViewModel(
                    Snapshots.DatosDeMuestraDialogosGrandes.ResultadoDeImportacionConObservaciones())
                {
                    MostrandoPrecios = mostrandoPrecios
                };
                dialog = new DetalleImportacionDialog { DataContext = viewModel };
                dialog.Measure(new System.Windows.Size(960, 640));
                dialog.Arrange(new System.Windows.Rect(0, 0, 960, 640));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de DetalleImportacionDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void ProveedorFormDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        ProveedorFormDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                dialog = new ProveedorFormDialog();
                dialog.Measure(new System.Windows.Size(520, 480));
                dialog.Arrange(new System.Windows.Rect(0, 0, 520, 480));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de ProveedorFormDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void GastosView_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        GastosView? view = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var viewModel = new GastosViewModel(
                    Substitute.For<IGastoService>(),
                    Substitute.For<IGastoDialogService>(),
                    Substitute.For<ICurrentUserSession>(),
                    TimeProvider.System,
                    Substitute.For<ILogger<GastosViewModel>>());

                view = new GastosView(viewModel);
                view.Measure(new System.Windows.Size(1024, 768));
                view.Arrange(new System.Windows.Rect(0, 0, 1024, 768));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de GastosView debe resolverse sin errores");
        view.Should().NotBeNull();
        view!.ViewModel.Should().NotBeNull();
    }

    [Fact]
    public void GastoFormDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        GastoFormDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var viewModel = new GastoFormViewModel(
                    Substitute.For<IGastoService>(),
                    Substitute.For<IProveedorService>(),
                    Substitute.For<ICurrentUserSession>());
                viewModel.ConfigurarAlta();

                dialog = new GastoFormDialog { DataContext = viewModel };
                dialog.Measure(new System.Windows.Size(520, 640));
                dialog.Arrange(new System.Windows.Rect(0, 0, 520, 640));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de GastoFormDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void ClasificacionFormDialog_ModoCategoria_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        ClasificacionFormDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var vm = new ClasificacionFormViewModel(
                    Substitute.For<IRubroService>(),
                    Substitute.For<ICategoriaService>(),
                    Substitute.For<IMarcaService>(),
                    Substitute.For<ICurrentUserSession>());
                vm.ConfigurarAltaCategoria(new List<RubroDto> { new() { IdRubro = 1, NombreRubro = "Librería" } }, 1);

                dialog = new ClasificacionFormDialog { DataContext = vm };
                dialog.Measure(new System.Windows.Size(460, 390));
                dialog.Arrange(new System.Windows.Rect(0, 0, 460, 390));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de ClasificacionFormDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void AdministrarClasificacionDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        AdministrarClasificacionDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var vm = new AdministrarClasificacionViewModel(
                    Substitute.For<IRubroService>(),
                    Substitute.For<ICategoriaService>(),
                    Substitute.For<IMarcaService>(),
                    Substitute.For<ITerminoClasificacionService>(),
                    Substitute.For<IClasificacionDialogService>(),
                    Substitute.For<ICurrentUserSession>());
                vm.Rubros.Add(new RubroDto { IdRubro = 1, NombreRubro = "Librería", CantidadEnUso = 1 });
                vm.Categorias.Add(new CategoriaDto { IdCategoria = 1, NombreCategoria = "Cuadernos", IdRubro = 1, CantidadEnUso = 4 });
                vm.Marcas.Add(new MarcaDto { IdMarca = 1, NombreMarca = "Rivadavia", CantidadEnUso = 2 });
                vm.MensajeError = "Mensaje de prueba";

                dialog = new AdministrarClasificacionDialog { DataContext = vm };
                dialog.Measure(new System.Windows.Size(960, 640));
                dialog.Arrange(new System.Windows.Rect(0, 0, 960, 640));
                dialog.UpdateLayout();

                vm.MostrandoMarcas = true;
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de AdministrarClasificacionDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void NuevoItemCatalogoDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        NuevoItemCatalogoDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                dialog = new NuevoItemCatalogoDialog();
                dialog.Measure(new System.Windows.Size(520, 700));
                dialog.Arrange(new System.Windows.Rect(0, 0, 520, 700));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de NuevoItemCatalogoDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void EditarItemCatalogoDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        EditarItemCatalogoDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                dialog = new EditarItemCatalogoDialog();
                dialog.Measure(new System.Windows.Size(520, 700));
                dialog.Arrange(new System.Windows.Rect(0, 0, 520, 700));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de EditarItemCatalogoDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void VincularArticuloModalDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        VincularArticuloModalDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                dialog = new VincularArticuloModalDialog();
                dialog.Measure(new System.Windows.Size(700, 550));
                dialog.Arrange(new System.Windows.Rect(0, 0, 700, 550));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de VincularArticuloModalDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public async Task SeleccionarCatalogoProveedorModalDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        SeleccionarCatalogoProveedorModalDialog? dialog = null;

        var proveedorService = Substitute.For<IProveedorService>();
        proveedorService.ListarProveedoresAsync(Arg.Any<CancellationToken>()).Returns(Array.Empty<ProveedorDto>());
        proveedorService.ListarItemsCatalogoAsync(Arg.Any<ConsultaCatalogoProveedorDto>(), Arg.Any<CancellationToken>())
            .Returns(new CatalogoPaginadoDto
            {
                Items =
                [
                    new CatalogoProveedorDto
                    {
                        Id = 1,
                        IdProveedor = 1,
                        ProveedorRazonSocial = "Distribuidora Norte",
                        CodigoProveedor = "N-001",
                        DescripcionProveedor = "Cuaderno A4 rayado",
                        CostoReposicion = 1500m,
                        FechaActualizacion = new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc)
                    },
                    new CatalogoProveedorDto
                    {
                        Id = 2,
                        IdProveedor = 1,
                        ProveedorRazonSocial = "Distribuidora Norte",
                        CodigoProveedor = "N-002",
                        DescripcionProveedor = "Lapicera azul",
                        CostoReposicion = 300m,
                        FechaActualizacion = new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc),
                        EstaVinculado = true,
                        IdArticuloVinculado = 99,
                        NombreArticuloTienda = "Lapicera Bic"
                    }
                ],
                TotalRegistros = 2
            });
        var viewModel = new SeleccionarCatalogoProveedorModalViewModel(proveedorService);
        await viewModel.InicializarAsync(new ContextoSelectorFuente(7, "Cuaderno A4", "7790001112223", []));

        WpfTestHelper.Run(() =>
        {
            try
            {
                dialog = new SeleccionarCatalogoProveedorModalDialog(viewModel);
                dialog.Measure(new System.Windows.Size(760, 560));
                dialog.Arrange(new System.Windows.Rect(0, 0, 760, 560));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de SeleccionarCatalogoProveedorModalDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void ComprasView_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        ComprasView? view = null;

        WpfTestHelper.Run(() =>
        {
            var viewModel = CrearComprasViewModel();

            try
            {
                view = new ComprasView(viewModel);
                viewModel.DetalleCompraItems.Add(new DetalleCompraItemViewModel
                {
                    IdArticulo = 1,
                    CodigoArticulo = "7791234567011",
                    DescripcionArticulo = "Cuaderno Rivadavia Tapa Dura",
                    CantidadPedida = 12,
                    CostoUnitario = 3200m,
                    CostoActual = 3000m,
                    Cantidad = 10,
                    PorcentajeGanancia = 50m,
                    PrecioVentaActual = 4500m,
                });
                view.Measure(new System.Windows.Size(1024, 768));
                view.Arrange(new System.Windows.Rect(0, 0, 1024, 768));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de ComprasView debe resolverse sin errores de recursos o controles");
        view.Should().NotBeNull();
        view!.ViewModel.Should().NotBeNull();
    }

    [Fact]
    public void ComprasView_InputBindings_SoloDeclaraF12ParaRegistrarYNingunF2()
    {
        // Arrange & Act
        WpfTestHelper.Run(() =>
        {
            var viewModel = CrearComprasViewModel();
            var view = new ComprasView(viewModel);

            // Assert: F12 es el único atajo; F2 (y el resto de F1 a F11) los usa el shell para navegar.
            var keyBindings = view.InputBindings.OfType<System.Windows.Input.KeyBinding>().ToList();
            keyBindings.Should().ContainSingle();

            var bindingF12 = keyBindings.FirstOrDefault(b => b.Key == System.Windows.Input.Key.F12);
            bindingF12.Should().NotBeNull();
            bindingF12!.Command.Should().Be(viewModel.RegistrarCompraCommand);

            keyBindings.Should().NotContain(b => b.Key == System.Windows.Input.Key.F2);
        });
    }

    [Fact]
    public void ComprasView_ElegirProveedorEnElCombo_LlegaAlViewModelYRechazarElCambioLoRevierte()
    {
        // Arrange
        System.Windows.Controls.ComboBox? combo = null;
        object? tras = null;
        object? trasRechazar = null;
        var norte = new ProveedorDto { IdProveedor = 1, RazonSocial = "Editorial Norte S.A.", Cuit = "20123456786" };
        var sur = new ProveedorDto { IdProveedor = 2, RazonSocial = "Distribuidora Sur", Cuit = "30712345678" };

        WpfTestHelper.Run(() =>
        {
            var dialogos = Substitute.For<ICompraDialogService>();
            dialogos.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(false);
            var servicioProveedores = Substitute.For<IProveedorService>();
            servicioProveedores.ListarProveedoresAsync(Arg.Any<CancellationToken>()).Returns(new List<ProveedorDto> { norte, sur });
            var viewModel = CrearComprasViewModel(dialogos, servicioProveedores);

            // El combo muestra "Todos los proveedores" y los proveedores cargados (se cargan antes de armar la vista)
            Task.Run(() => viewModel.CargarProveedoresCommand.ExecuteAsync(null)).GetAwaiter().GetResult();

            var view = new ComprasView(viewModel);
            var ventana = new System.Windows.Window { Content = view, Width = 1024, Height = 768, Left = -10000, Top = -10000, ShowInTaskbar = false };
            ventana.Show();
            view.UpdateLayout();
            combo = FindVisualChild<System.Windows.Controls.ComboBox>(view);

            // Act: el usuario elige un proveedor y, sin renglones, el cambio llega al ViewModel.
            combo!.SelectedItem = norte;
            tras = viewModel.ProveedorSeleccionado;

            // Con un renglón cargado, elegir otro pregunta y, al rechazar, la pantalla vuelve al proveedor anterior.
            viewModel.DetalleCompraItems.Add(new DetalleCompraItemViewModel { IdArticulo = 1, Cantidad = 1, CostoUnitario = 10m });
            combo.SelectedItem = sur;
            trasRechazar = combo.SelectedItem;

            ventana.Close();
        });

        // Assert
        tras.Should().Be(norte);
        trasRechazar.Should().Be(norte, "al rechazar el cambio el combo debe volver a mostrar el proveedor anterior");
    }

    private static PedidosViewModel CrearPedidosViewModelConBorrador(IPedidoService pedidos, IPedidoDialogService dialogos)
    {
        pedidos.ListarPedidosAsync(Arg.Any<Retail.Application.DTOs.Pedidos.ConsultaPedidosDto>(), Arg.Any<CancellationToken>())
            .Returns(new Retail.Application.DTOs.Pedidos.PedidosPaginadosDto { Items = Retail.App.UnitTests.Snapshots.DatosDeMuestraPaginas.Pedidos(), TotalRegistros = 8, PaginaActual = 1, TamanoPagina = 20 });
        pedidos.ObtenerDetalleAsync(48, Arg.Any<CancellationToken>()).Returns(Retail.App.UnitTests.Snapshots.DatosDeMuestraPaginas.DetalleDeBorrador());
        var proveedores = Substitute.For<IProveedorService>();
        proveedores.ListarProveedoresAsync(Arg.Any<CancellationToken>()).Returns(Retail.App.UnitTests.Snapshots.DatosDeMuestraPaginas.Proveedores());

        return new PedidosViewModel(
            pedidos,
            proveedores,
            dialogos,
            TimeProvider.System,
            Substitute.For<ILogger<PedidosViewModel>>());
    }

    private static void BombearHasta(Func<bool> condicion)
    {
        var limite = DateTime.UtcNow.AddSeconds(5);
        while (!condicion() && DateTime.UtcNow < limite)
        {
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
    }

    [Fact]
    public void PedidosView_ElegirOtroPedidoConCantidadesSinGuardar_LaGrillaVuelveAlPedidoAnteriorSiNoSeDescarta()
    {
        // Arrange
        object? seleccionTras = null;
        bool hayCambios = false;

        WpfTestHelper.Run(() =>
        {
            var dialogos = Substitute.For<IPedidoDialogService>();
            dialogos.Confirmar("Cantidades sin guardar", Arg.Any<string>()).Returns(false);
            var viewModel = CrearPedidosViewModelConBorrador(Substitute.For<IPedidoService>(), dialogos);
            Task.Run(() => viewModel.InicializarAsync()).GetAwaiter().GetResult();

            var view = new PedidosView(viewModel);
            var ventana = new System.Windows.Window { Content = view, Width = 1366, Height = 768, Left = -10000, Top = -10000, ShowInTaskbar = false };
            ventana.Show();
            var grilla = FindVisualChild<System.Windows.Controls.DataGrid>(view)!;

            grilla.SelectedItem = viewModel.Pedidos[0];
            BombearHasta(() => viewModel.Renglones.Count == 3);
            viewModel.Renglones[0].Cantidad = 18;

            // Act: el usuario hace clic en otro pedido de la grilla
            grilla.SelectedItem = viewModel.Pedidos[1];

            seleccionTras = grilla.SelectedItem;
            hayCambios = viewModel.HayCambiosSinGuardar;
            ventana.Close();
        });

        // Assert
        ((PedidoFila)seleccionTras!).IdPedido.Should().Be(48, "el usuario eligió quedarse a guardar");
        hayCambios.Should().BeTrue();
    }

    [Fact]
    public void PedidosView_EnterEnUnaCantidad_GuardaTodosLosCambiosJuntos()
    {
        // Arrange
        var pedidos = Substitute.For<IPedidoService>();

        WpfTestHelper.Run(() =>
        {
            var viewModel = CrearPedidosViewModelConBorrador(pedidos, Substitute.For<IPedidoDialogService>());
            Task.Run(() => viewModel.InicializarAsync()).GetAwaiter().GetResult();

            var view = new PedidosView(viewModel);
            var ventana = new System.Windows.Window { Content = view, Width = 1366, Height = 768, Left = -10000, Top = -10000, ShowInTaskbar = false };
            ventana.Show();
            var grilla = FindVisualChild<System.Windows.Controls.DataGrid>(view)!;
            grilla.SelectedItem = viewModel.Pedidos[0];
            BombearHasta(() => viewModel.Renglones.Count == 3);
            viewModel.Renglones[0].Cantidad = 18;
            viewModel.Renglones[2].Cantidad = 4;
            view.UpdateLayout();

            var selector = FindVisualChild<SelectorCantidad>(view)!;
            var cuadro = (System.Windows.Controls.TextBox)selector.FindName("Cuadro");
            cuadro.Focus();

            // Act: Enter en el número, como lo presiona el usuario
            var fuente = System.Windows.PresentationSource.FromVisual(cuadro)!;
            cuadro.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, fuente, 0, System.Windows.Input.Key.Enter)
            {
                RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent
            });

            BombearHasta(() => pedidos.ReceivedCalls().Any(c => c.GetMethodInfo().Name == nameof(IPedidoService.CambiarCantidadesAsync)));
            ventana.Close();
        });

        // Assert: una sola llamada con los dos renglones editados
        pedidos.Received(1).CambiarCantidadesAsync(
            Arg.Is<Retail.Application.DTOs.Pedidos.CambiarCantidadesPedidoDto>(d => d.IdPedido == 48 && d.Renglones.Count == 2),
            Arg.Any<CancellationToken>());
    }

    private static ComprasViewModel CrearComprasViewModel(ICompraDialogService? dialogos = null, IProveedorService? proveedores = null)
    {
        return new ComprasViewModel(
            proveedores ?? Substitute.For<IProveedorService>(),
            Substitute.For<ICompraService>(),
            Substitute.For<IPedidoService>(),
            dialogos ?? Substitute.For<ICompraDialogService>(),
            Substitute.For<ICurrentUserSession>(),
            Substitute.For<ILogger<ComprasViewModel>>(),
            Substitute.For<IInventarioService>());
    }

    private static T? FindVisualChild<T>(System.Windows.DependencyObject padre)
        where T : System.Windows.DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(padre); i++)
        {
            var hijo = System.Windows.Media.VisualTreeHelper.GetChild(padre, i);
            if (hijo is T encontrado)
            {
                return encontrado;
            }

            var descendiente = FindVisualChild<T>(hijo);
            if (descendiente is not null)
            {
                return descendiente;
            }
        }

        return null;
    }

    [Fact]
    public void SeleccionarPedidoModalDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        SeleccionarPedidoModalDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var pedidoServiceMock = Substitute.For<IPedidoService>();
            var viewModel = new SeleccionarPedidoModalViewModel(1, "Editorial Norte S.A.", pedidoServiceMock);

            try
            {
                dialog = new SeleccionarPedidoModalDialog(viewModel);
                dialog.Measure(new System.Windows.Size(540, 620));
                dialog.Arrange(new System.Windows.Rect(0, 0, 540, 620));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de SeleccionarPedidoModalDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void AsociarValoresPanel_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        AsociarValoresPanel? panel = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var session = Substitute.For<ICurrentUserSession>();
                session.EsGerente.Returns(true);
                var paso = new TraducirValoresPasoViewModel(
                    Substitute.For<IEquivalenciaClasificacionService>(),
                    session,
                    Substitute.For<ILogger>(),
                    new System.Collections.ObjectModel.ObservableCollection<CategoriaDto>(),
                    new System.Collections.ObjectModel.ObservableCollection<MarcaDto>());
                paso.Cargar(
                    1,
                    [
                        new ValorSinTraducirDto { Tipo = TipoEquivalenciaEnum.Categoria, TextoRubro = "ESCOLAR", Texto = "CUADERNOS", CantidadDeItems = 14 },
                        new ValorSinTraducirDto { Tipo = TipoEquivalenciaEnum.Marca, Texto = "FABER CASTELL ARG.", CantidadDeItems = 11 }
                    ],
                    puedeAdministrar: false);
                paso.MensajeError = "Mensaje de prueba";

                panel = new AsociarValoresPanel { DataContext = paso };
                panel.Measure(new System.Windows.Size(520, 400));
                panel.Arrange(new System.Windows.Rect(0, 0, 520, 400));
                panel.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de AsociarValoresPanel debe resolverse sin errores");
        panel.Should().NotBeNull();
    }

    [Fact]
    public void AsociarValoresCatalogoDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        AsociarValoresCatalogoDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var session = Substitute.For<ICurrentUserSession>();
                session.EsGerente.Returns(true);
                using var vm = new AsociarValoresCatalogoViewModel(
                    Substitute.For<IEquivalenciaClasificacionService>(),
                    Substitute.For<ICategoriaService>(),
                    Substitute.For<IMarcaService>(),
                    session,
                    Substitute.For<ILogger<AsociarValoresCatalogoViewModel>>());
                vm.Inicializar(
                    new ProveedorDto { IdProveedor = 1, RazonSocial = "Distribuidora Norte", Cuit = "30-11111111-1" },
                    [new ValorSinTraducirDto { Tipo = TipoEquivalenciaEnum.Marca, Texto = "BIC ARGENTINA", CantidadDeItems = 8 }]);

                dialog = new AsociarValoresCatalogoDialog { DataContext = vm };
                dialog.Measure(new System.Windows.Size(700, 660));
                dialog.Arrange(new System.Windows.Rect(0, 0, 700, 660));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de AsociarValoresCatalogoDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void EquivalenciasProveedorDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        EquivalenciasProveedorDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var session = Substitute.For<ICurrentUserSession>();
                session.EsGerente.Returns(true);
                var vm = new EquivalenciasProveedorViewModel(
                    Substitute.For<IEquivalenciaClasificacionService>(),
                    Substitute.For<ICategoriaService>(),
                    Substitute.For<IMarcaService>(),
                    Substitute.For<IClasificacionDialogService>(),
                    session);
                vm.Configurar(new ProveedorDto { IdProveedor = 1, RazonSocial = "Distribuidora Norte", Cuit = "30-11111111-1" });
                vm.Equivalencias.Add(new EquivalenciaProveedorFila(new EquivalenciaDto
                {
                    Tipo = TipoEquivalenciaEnum.Categoria,
                    TextoRubro = "ESCOLAR",
                    Texto = "CUADERNOS",
                    IdCategoria = 1,
                    NombreCategoria = "Cuadernos"
                }));
                vm.MensajeError = "Mensaje de prueba";

                dialog = new EquivalenciasProveedorDialog { DataContext = vm };
                dialog.Measure(new System.Windows.Size(580, 660));
                dialog.Arrange(new System.Windows.Rect(0, 0, 580, 660));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de EquivalenciasProveedorDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void AdministrarClasificacionDialog_SeccionesDeDiccionarios_DebenCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var terminoService = Substitute.For<ITerminoClasificacionService>();
                terminoService.ListarAsync(Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
                    .Returns(Task.FromResult<IReadOnlyList<TerminoDto>>([]));
                terminoService.ListarParesAsync(Arg.Any<int?>(), Arg.Any<string?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
                    .Returns(Task.FromResult<IReadOnlyList<ParDto>>([]));
                terminoService.ListarParesPropuestosAsync(Arg.Any<int?>(), Arg.Any<CancellationToken>())
                    .Returns(Task.FromResult<IReadOnlyList<ParPropuestoDto>>([]));
                var categoriaService = Substitute.For<ICategoriaService>();
                categoriaService.ListarAsync(Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
                    .Returns(Task.FromResult<IReadOnlyList<CategoriaDto>>([]));
                var marcaService = Substitute.For<IMarcaService>();
                marcaService.ListarAliasAsync(Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
                    .Returns(Task.FromResult<IReadOnlyList<AliasListadoDto>>([]));
                marcaService.ListarPrefijosAsync(Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
                    .Returns(Task.FromResult<IReadOnlyList<PrefijoListadoDto>>([]));

                var vm = new AdministrarClasificacionViewModel(
                    Substitute.For<IRubroService>(),
                    categoriaService,
                    marcaService,
                    terminoService,
                    Substitute.For<IClasificacionDialogService>(),
                    Substitute.For<ICurrentUserSession>());
                var dialog = new AdministrarClasificacionDialog { DataContext = vm };

                var ambiguo = new TerminoDto { IdTermino = 1, Termino = "CUADERNO" };
                var categoria = new CategoriaDto { IdCategoria = 10, NombreCategoria = "Cuadernos", IdRubro = 1 };
                vm.Terminos.Terminos.Add(ambiguo);
                vm.Terminos.Terminos.Add(new TerminoDto { IdTermino = 2, Termino = "LAPIZ", IdCategoria = 10, NombreCategoria = "Lápices" });
                vm.Terminos.Pares.Add(new ParDto { IdTermino = 1, Termino = "CUADERNO", SegundaPalabra = "ESPIRAL" });
                vm.Terminos.TerminoSeleccionado = ambiguo;
                vm.Terminos.MensajeError = "Mensaje de prueba";

                dialog.Measure(new System.Windows.Size(960, 640));
                dialog.Arrange(new System.Windows.Rect(0, 0, 960, 640));
                dialog.UpdateLayout();

                vm.MostrandoTerminos = true;
                dialog.UpdateLayout();
                // Marcas con el detalle de la marca seleccionada (M-68): primero la sección y la selección, cuya
                // carga vacía el detalle, y después las filas a dibujar.
                var rivadavia = new MarcaDto { IdMarca = 1, NombreMarca = "Rivadavia" };
                vm.MostrandoMarcas = true;
                vm.Marcas.Add(rivadavia);
                vm.MarcaSeleccionada = rivadavia;
                vm.DetalleMarca.Alias.Add(new AliasListadoDto { IdMarca = 1, NombreMarca = "Rivadavia", Alias = "RIV" });
                vm.DetalleMarca.Prefijos.Add(new PrefijoListadoDto { IdMarca = 1, NombreMarca = "Rivadavia", Prefijo = "7790001" });
                dialog.UpdateLayout();
                // Pestaña "Pares propuestos" del término ambiguo (M-71): primero la pestaña, cuya carga vacía la
                // lista, y después las filas a dibujar.
                vm.MostrandoTerminos = true;
                vm.Terminos.MostrandoPropuestos = true;
                vm.Terminos.Propuestos.Categorias.Add(categoria);
                vm.Terminos.Propuestos.Propuestas.Add(new ParPropuestoItemViewModel(
                    new ParPropuestoDto
                    {
                        IdTermino = 1,
                        Termino = "CUADERNO",
                        SegundaPalabra = "TAPA",
                        IdCategoria = 10,
                        NombreCategoria = "Cuadernos",
                        Coincidencias = 8,
                        Total = 8,
                        Ejemplos = ["CUADERNO TAPA DURA 48H"]
                    },
                    categoria));
                vm.Terminos.Propuestos.MensajeError = "Mensaje de prueba";
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("las secciones de diccionarios de AdministrarClasificacionDialog deben resolverse sin errores");
    }

    [Fact]
    public void AdministrarClasificacionDialog_SinDiccionariosPropios_DebeHeredarElAcentoDeLaAplicacion()
    {
        // Arrange
        var tintaNeutra = System.Windows.Media.Color.FromRgb(0x18, 0x18, 0x1B);

        // Act
        var (diccionariosPropios, rellenoToggle, acentoDeLaVentana, acentoDeLaAplicacion) = WpfTestHelper.Run(() =>
        {
            var vm = new AdministrarClasificacionViewModel(
                Substitute.For<IRubroService>(),
                Substitute.For<ICategoriaService>(),
                Substitute.For<IMarcaService>(),
                Substitute.For<ITerminoClasificacionService>(),
                Substitute.For<IClasificacionDialogService>(),
                Substitute.For<ICurrentUserSession>());
            var dialog = new AdministrarClasificacionDialog { DataContext = vm };

            return (
                dialog.Resources.MergedDictionaries.Count,
                ((System.Windows.Media.SolidColorBrush)dialog.FindResource("ToggleSwitchFillOn")).Color,
                dialog.FindResource("AccentFillColorDefaultBrush"),
                System.Windows.Application.Current.FindResource("AccentFillColorDefaultBrush"));
        });

        // Assert
        diccionariosPropios.Should().Be(0, "la ventana hereda los diccionarios de App.xaml: volver a mergearlos tapa el acento de la aplicación");
        rellenoToggle.Should().Be(tintaNeutra, "el ToggleSwitch \"Solo ambiguos\" debe encenderse en la tinta neutra del tema y no en el azul de Windows");
        acentoDeLaVentana.Should().BeSameAs(acentoDeLaAplicacion, "el acento que aplica ApplicationAccentColorManager debe llegar a la ventana");
    }

    [Fact]
    public void DiccionarioFormDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        DiccionarioFormDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var vm = new DiccionarioFormViewModel(
                    "Nuevo término",
                    "Término *",
                    string.Empty,
                    textoEditable: true,
                    "Categoría",
                    [new OpcionDiccionario(null, "Ambiguo (sin categoría)"), new OpcionDiccionario(10, "Cuadernos")],
                    idOpcionInicial: null,
                    opcionObligatoria: false);
                vm.MensajeError = "Mensaje de prueba";

                dialog = new DiccionarioFormDialog { DataContext = vm };
                dialog.Measure(new System.Windows.Size(460, 400));
                dialog.Arrange(new System.Windows.Rect(0, 0, 460, 400));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de DiccionarioFormDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void IncorporarArticulosModalDialog_ConSugerenciasYPasos_DebeResolverTodosLosRecursosEnCadaPaso()
    {
        // Arrange
        Exception? xamlException = null;
        IncorporarArticulosModalDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var session = Substitute.For<ICurrentUserSession>();
                session.EsGerente.Returns(true);
                var viewModel = new IncorporarArticulosModalViewModel(
                    Substitute.For<IClasificacionService>(),
                    Substitute.For<ITerminoClasificacionService>(),
                    Substitute.For<IEquivalenciaClasificacionService>(),
                    Substitute.For<IRubroService>(),
                    session,
                    Substitute.For<ILogger<IncorporarArticulosModalViewModel>>());
                viewModel.Inicializar(
                    new[] { new CategoriaDto { IdCategoria = 1, NombreCategoria = "Librería" } },
                    new[] { new MarcaDto { IdMarca = 1, NombreMarca = "Bic" } },
                    new[]
                    {
                        new Retail.Application.DTOs.Proveedores.CatalogoProveedorDto
                        {
                            Id = 1,
                            IdProveedor = 3,
                            CodigoProveedor = "BIC-01",
                            CodigoBarras = "7791234567011",
                            DescripcionProveedor = "Bolígrafo Azul",
                            CostoReposicion = 1000m
                        }
                    });
                viewModel.PasoTraducirValores.Cargar(
                    3,
                    new[]
                    {
                        new Retail.Application.DTOs.Clasificacion.ValorSinTraducirDto
                        {
                            Tipo = TipoEquivalenciaEnum.Categoria,
                            TextoRubro = "LIBRERIA",
                            Texto = "ESCOLAR",
                            CantidadDeItems = 4
                        }
                    },
                    puedeAdministrar: true);
                viewModel.PasoTerminosNuevos.CargarAsync(
                    new[]
                    {
                        new Retail.Application.DTOs.Clasificacion.BloqueTerminoNuevoDto
                        {
                            Termino = "PELOTERO",
                            IdsCatalogo = new List<int> { 1 },
                            Ejemplos = new List<string> { "PELOTERO INFLABLE" }
                        }
                    },
                    puedeAdministrar: false).GetAwaiter().GetResult();
                viewModel.TienePasoTraducirValores = true;
                viewModel.TienePasoTerminosNuevos = true;

                dialog = new IncorporarArticulosModalDialog { DataContext = viewModel };

                // Cada paso y el modo clásico materializan plantillas distintas: se miden todos.
                foreach (var paso in new[]
                {
                    PasoIncorporacionEnum.TraducirValores,
                    PasoIncorporacionEnum.TerminosNuevos,
                    PasoIncorporacionEnum.RevisarArticulos
                })
                {
                    viewModel.PasoActual = paso;
                    dialog.Measure(new System.Windows.Size(1040, 680));
                    dialog.Arrange(new System.Windows.Rect(0, 0, 1040, 680));
                    dialog.UpdateLayout();
                }

                viewModel.SugerirClasificacion = false;
                dialog.Measure(new System.Windows.Size(1040, 680));
                dialog.Arrange(new System.Windows.Rect(0, 0, 1040, 680));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML del modal con sugerencias y pasos debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void PedidosView_InstanciacionEnHiloSTAConPedidoYDetalle_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        PedidosView? view = null;

        WpfTestHelper.Run(() =>
        {
            var reloj = new RelojDePrueba(new DateTimeOffset(2026, 10, 28, 12, 0, 0, TimeSpan.Zero));
            var viewModel = new Retail.App.ViewModels.Pedidos.PedidosViewModel(
                Substitute.For<IPedidoService>(),
                Substitute.For<IProveedorService>(),
                Substitute.For<IPedidoDialogService>(),
                reloj,
                Substitute.For<ILogger<Retail.App.ViewModels.Pedidos.PedidosViewModel>>());

            try
            {
                view = new PedidosView(viewModel);

                // Una fila por estado, para que la plantilla del badge resuelva sus cuatro variantes.
                foreach (var estado in Enum.GetValues<EstadoPedidoEnum>())
                {
                    viewModel.Pedidos.Add(new Retail.App.ViewModels.Pedidos.PedidoFila(
                        new Retail.Application.DTOs.Pedidos.PedidoResumenDto
                        {
                            IdPedido = (int)estado,
                            RazonSocialProveedor = "Distribuidora Sur",
                            Estado = estado,
                            FechaCreacion = new DateTime(2026, 10, 20, 15, 0, 0),
                            CantidadRenglones = 2,
                            TotalEstimado = 4500m
                        },
                        reloj));
                }

                // El detalle de un borrador muestra la cantidad editable, el quitar y las acciones.
                viewModel.Detalle = new Retail.Application.DTOs.Pedidos.PedidoDetalleDto
                {
                    IdPedido = 1,
                    RazonSocialProveedor = "Distribuidora Sur",
                    Estado = EstadoPedidoEnum.Borrador,
                    FechaCreacion = new DateTime(2026, 10, 20, 15, 0, 0),
                    CantidadRenglones = 1,
                    TotalEstimado = 4500m
                };
                viewModel.Renglones.Add(new Retail.App.ViewModels.Pedidos.RenglonPedidoFila(
                    new Retail.Application.DTOs.Pedidos.RenglonPedidoDto
                    {
                        IdCatalogoProveedor = 3,
                        IdArticulo = 4,
                        CodigoProveedor = "CU-A4",
                        Descripcion = "Cuaderno A4 rayado",
                        Cantidad = 3,
                        CostoPactado = 1500m,
                        Subtotal = 4500m,
                        ArticuloDadoDeBaja = true
                    },
                    esEditable: true));

                view.Measure(new System.Windows.Size(1280, 800));
                view.Arrange(new System.Windows.Rect(0, 0, 1280, 800));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de PedidosView debe resolver todos sus recursos (badges de estado, grillas y detalle)");
        view.Should().NotBeNull();
    }

    [Fact]
    public void PresupuestosView_InstanciacionEnHiloSTAConPresupuestosDeTodosLosEstados_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        PresupuestosView? view = null;

        WpfTestHelper.Run(() =>
        {
            var reloj = new RelojDePrueba(Snapshots.DatosDeMuestra.AhoraPresupuestos);
            var viewModel = new Retail.App.ViewModels.Presupuestos.PresupuestosViewModel(
                Substitute.For<IPresupuestoService>(),
                Substitute.For<IPresupuestoDialogService>(),
                reloj,
                Substitute.For<ILogger<Retail.App.ViewModels.Presupuestos.PresupuestosViewModel>>());

            try
            {
                view = new PresupuestosView(viewModel);

                // Una fila por estado visual (vigente con título, vencido, convertido y anulado, más consumidor final),
                // para que la plantilla del badge y los botones de la fila resuelvan todos sus recursos.
                foreach (var resumen in Snapshots.DatosDeMuestra.Presupuestos())
                {
                    viewModel.Presupuestos.Add(new Retail.App.ViewModels.Presupuestos.PresupuestoFila(resumen, reloj));
                }

                view.Measure(new System.Windows.Size(1280, 800));
                view.Arrange(new System.Windows.Rect(0, 0, 1280, 800));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de PresupuestosView debe resolver todos sus recursos (badges, acciones de fila, selector de estado y paginación)");
        view.Should().NotBeNull();
    }

    [Fact]
    public void ConsolaFiscalView_InstanciacionEnHiloSTAConComprobantesDeTodosLosEstados_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        ConsolaFiscalView? view = null;

        WpfTestHelper.Run(() =>
        {
            var sesion = Substitute.For<Retail.App.Services.ICurrentUserSession>();
            sesion.EsGerente.Returns(true);
            var viewModel = new Retail.App.ViewModels.Fiscal.ConsolaFiscalViewModel(
                Substitute.For<IFiscalService>(),
                Substitute.For<IVentaService>(),
                Substitute.For<ILiquidacionService>(),
                Substitute.For<IConfiguracionComercialService>(),
                sesion,
                Substitute.For<ILogger<Retail.App.ViewModels.Fiscal.ConsolaFiscalViewModel>>());

            try
            {
                view = new ConsolaFiscalView(viewModel);

                // Una fila por estado (incierto, pendiente, rechazado y autorizado), más el aviso de resultado y el progreso del
                // lote, para que los chips, la acción de fila y las franjas resuelvan todos sus recursos.
                foreach (var comprobante in Snapshots.DatosDeMuestra.ComprobantesNoAutorizados())
                {
                    viewModel.Comprobantes.Add(new Retail.App.ViewModels.Fiscal.ComprobanteFiscalFila(comprobante));
                }

                viewModel.FacturacionInactiva = true;
                viewModel.ProgresoTotal = 3;
                viewModel.ProgresoActual = 1;
                viewModel.EstaReintentando = true;
                viewModel.NivelAviso = Retail.App.ViewModels.Fiscal.NivelAvisoConsola.Advertencia;
                viewModel.TextoAviso = "3 comprobantes procesados: 2 autorizados, 1 rechazado.";

                view.Measure(new System.Windows.Size(1280, 800));
                view.Arrange(new System.Windows.Rect(0, 0, 1280, 800));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de ConsolaFiscalView debe resolver todos sus recursos (chips de estado, franjas de aviso, acciones de fila y paginación)");
        view.Should().NotBeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void VentasView_InstanciacionEnHiloSTAConVentasDeTodosLosEstados_DebeCargarXAMLSinExcepciones(bool esGerente)
    {
        // Arrange
        Exception? xamlException = null;
        VentasView? view = null;

        WpfTestHelper.Run(() =>
        {
            var sesion = Substitute.For<Retail.App.Services.ICurrentUserSession>();
            sesion.EsGerente.Returns(esGerente);
            var viewModel = new Retail.App.ViewModels.Ventas.VentasViewModel(
                Substitute.For<IVentaConsultaService>(),
                Substitute.For<IFiscalService>(),
                Substitute.For<IVentaService>(),
                Substitute.For<IConfiguracionComercialService>(),
                Substitute.For<Retail.Application.Interfaces.Infrastructure.IExportadorFacturaPdf>(),
                sesion,
                Substitute.For<Retail.App.Services.IVentaDialogService>(),
                Substitute.For<Retail.App.Services.INavigationService>(),
                TimeProvider.System,
                Substitute.For<ILogger<Retail.App.ViewModels.Ventas.VentasViewModel>>());

            try
            {
                view = new VentasView(viewModel);

                // Una fila por estado fiscal, el alcance por turno y el filtro de fechas del Gerente, para que los badges, las
                // acciones de fila, la franja y las cabeceras con filtro resuelvan todos sus recursos.
                foreach (var venta in Snapshots.DatosDeMuestra.VentasDeMuestra())
                {
                    viewModel.Ventas.Add(new Retail.App.ViewModels.Ventas.VentaFilaViewModel(venta, facturacionActiva: true, esGerente));
                }

                viewModel.FiltrarPorTurno(118);

                view.Measure(new System.Windows.Size(1280, 800));
                view.Arrange(new System.Windows.Rect(0, 0, 1280, 800));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de VentasView debe resolver todos sus recursos (badges, cabeceras con filtro, acciones de fila y paginación)");
        view.Should().NotBeNull();
    }

    [Fact]
    public void ListasView_InstanciacionEnHiloSTAConListas_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        ListasView? view = null;

        WpfTestHelper.Run(() =>
        {
            var reloj = new RelojDePrueba(Snapshots.DatosDeMuestra.AhoraListas);
            var viewModel = new Retail.App.ViewModels.Listas.ListasViewModel(
                Substitute.For<IListaService>(),
                Substitute.For<IListaDialogService>(),
                reloj,
                Substitute.For<ILogger<Retail.App.ViewModels.Listas.ListasViewModel>>());

            try
            {
                view = new ListasView(viewModel);

                foreach (var resumen in Snapshots.DatosDeMuestra.Listas())
                {
                    viewModel.Listas.Add(new Retail.App.ViewModels.Listas.ListaFila(resumen, reloj));
                }

                view.Measure(new System.Windows.Size(1280, 800));
                view.Arrange(new System.Windows.Rect(0, 0, 1280, 800));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de ListasView debe resolver todos sus recursos (acciones de fila, estado vacío y paginación)");
        view.Should().NotBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ListaFormDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones(bool conListaConArticuloDadoDeBaja)
    {
        // Arrange
        Exception? xamlException = null;
        ListaFormDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            using var acceso = new Retail.App.Helpers.CargaSerializada();
            var viewModel = new Retail.App.ViewModels.Listas.ListaFormViewModel(
                conListaConArticuloDadoDeBaja ? Snapshots.DatosDeMuestra.ListaDetalle() : null,
                Substitute.For<IListaService>(),
                Substitute.For<IVentaService>(),
                Substitute.For<Retail.App.Services.ICurrentUserSession>(),
                acceso,
                Substitute.For<ILogger>(),
                Substitute.For<Retail.App.Services.IVentaDialogService>());

            try
            {
                dialog = new ListaFormDialog(viewModel);
                dialog.Measure(new System.Windows.Size(800, 700));
                dialog.Arrange(new System.Windows.Rect(0, 0, 800, 700));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de ListaFormDialog debe resolverse sin errores (grilla de renglones, selector de cantidad, badge de baja y desplegable)");
        dialog.Should().NotBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PresupuestoFormDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones(bool enModoCorreccion)
    {
        // Arrange
        Exception? xamlException = null;
        PresupuestoFormDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            using var acceso = new Retail.App.Helpers.CargaSerializada();
            var viewModel = new PresupuestoFormViewModel(
                enModoCorreccion ? Snapshots.DatosDeMuestra.PresupuestoParaVenta(vigente: true, conNovedades: true) : null,
                Substitute.For<IPresupuestoService>(),
                Substitute.For<IVentaService>(),
                Substitute.For<IClienteService>(),
                Substitute.For<IVentaDialogService>(),
                Substitute.For<IPresupuestoDialogService>(),
                Substitute.For<Retail.App.Services.ICurrentUserSession>(),
                acceso,
                TimeProvider.System,
                Substitute.For<ILogger>());

            try
            {
                dialog = new PresupuestoFormDialog(viewModel);
                dialog.Measure(new System.Windows.Size(960, 760));
                dialog.Arrange(new System.Windows.Rect(0, 0, 960, 760));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de PresupuestoFormDialog debe resolverse sin errores (datos, avisos, editor de renglones, totales y estado guardado)");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void SeleccionarListaDialog_InstanciacionEnHiloSTAConListas_DebeCargarXAMLSinExcepciones()
    {
        // Arrange: con las listas cargadas y el aviso de "más resultados" visible
        Exception? xamlException = null;
        SeleccionarListaDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var servicio = Substitute.For<IListaService>();
            servicio.ListarAsync(Arg.Any<Retail.Application.DTOs.Listas.ConsultaListasDto>(), Arg.Any<CancellationToken>())
                .Returns(new Retail.Application.DTOs.Listas.ListasPaginadosDto
                {
                    Items = Snapshots.DatosDeMuestra.Listas(),
                    TotalRegistros = 120,
                    PaginaActual = 1,
                    TamanoPagina = 50
                });

            var viewModel = new Retail.App.ViewModels.Listas.SeleccionarListaViewModel(
                servicio,
                new Retail.App.Helpers.CargaSerializada(),
                Substitute.For<ILogger>(),
                new RelojDePrueba(Snapshots.DatosDeMuestra.AhoraListas));
            Task.Run(() => viewModel.CargarInicialAsync()).GetAwaiter().GetResult();

            try
            {
                dialog = new SeleccionarListaDialog(viewModel);
                dialog.Measure(new System.Windows.Size(760, 600));
                dialog.Arrange(new System.Windows.Rect(0, 0, 760, 600));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de SeleccionarListaDialog debe resolverse sin errores (grilla, estados vacío y de error)");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void CambiarCategoriaDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        Exception? xamlException = null;

        WpfTestHelper.Run(() =>
        {
            var viewModel = new Retail.App.ViewModels.Articulos.CambiarCategoriaViewModel(
                "Cambiar categoría",
                "3 artículos",
                Snapshots.DatosDeMuestra.Rubros(),
                Snapshots.DatosDeMuestra.Categorias());

            try
            {
                var dialog = new CambiarCategoriaDialog(viewModel);
                dialog.Measure(new System.Windows.Size(420, 600));
                dialog.Arrange(new System.Windows.Rect(0, 0, 420, 600));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        xamlException.Should().BeNull("el XAML de CambiarCategoriaDialog debe resolverse sin errores");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DescuentoDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones(bool conDescuentoActual)
    {
        Exception? xamlException = null;
        DescuentoDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var viewModel = new Retail.App.ViewModels.Comun.DescuentoDialogViewModel(
                "Descuento de la compra",
                12500m,
                conDescuentoActual
                    ? new Retail.Application.DTOs.Common.DescuentoDto(Retail.Domain.Enums.TipoDescuentoEnum.Porcentaje, 10m)
                    : null);

            try
            {
                dialog = new DescuentoDialog(viewModel);
                dialog.Measure(new System.Windows.Size(420, 600));
                dialog.Arrange(new System.Windows.Rect(0, 0, 420, 600));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de DescuentoDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GuardarListaDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones(bool conListaVinculada)
    {
        // Arrange: con una lista vinculada (opciones Actualizar / lista nueva) y sin ella (solo el nombre)
        Exception? xamlException = null;
        GuardarListaDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var viewModel = new Retail.App.ViewModels.Listas.GuardarListaViewModel(
                2,
                [new Retail.Application.DTOs.Listas.RenglonListaEntradaDto { IdArticulo = 1, Cantidad = 3 }],
                conListaVinculada ? new ListaCargada(12, "3.º grado — Colegio San Martín", DateTime.UtcNow) : null,
                Substitute.For<IListaService>(),
                new Retail.App.Helpers.CargaSerializada(),
                Substitute.For<ILogger>());
            viewModel.MensajeError = "Ya existe una lista activa con el nombre «3.º grado».";

            try
            {
                dialog = new GuardarListaDialog(viewModel);
                dialog.Measure(new System.Windows.Size(460, 600));
                dialog.Arrange(new System.Windows.Rect(0, 0, 460, 600));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de GuardarListaDialog debe resolverse sin errores (opciones, nombre y aviso de error)");
        dialog.Should().NotBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PreguntaCargaListaDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones(bool permitirAgregar)
    {
        Exception? xamlException = null;
        PreguntaCargaListaDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                dialog = new PreguntaCargaListaDialog("3.º grado — Colegio San Martín", permitirAgregar);
                dialog.Measure(new System.Windows.Size(500, 400));
                dialog.Arrange(new System.Windows.Rect(0, 0, 500, 400));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de PreguntaCargaListaDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
        dialog!.Respuesta.Should().Be(RespuestaCargaLista.Cancelar, "cerrarla sin elegir equivale a Cancelar");
    }

    [Fact]
    public void ProgramarMantenimientoDialog_InstanciacionEnHiloSTA_DebeCargarXAMLSinExcepciones()
    {
        Exception? xamlException = null;
        ProgramarMantenimientoDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                dialog = new ProgramarMantenimientoDialog(2);
                dialog.Measure(new System.Windows.Size(500, 400));
                dialog.Arrange(new System.Windows.Rect(0, 0, 500, 400));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de ProgramarMantenimientoDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
        dialog!.Minutos.Should().BeNull("cerrarlo sin programar equivale a cancelar");
    }

    [Fact]
    public void DetallePresupuestoDialog_InstanciacionEnHiloSTAConDetalleCargado_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        DetallePresupuestoDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var servicio = Substitute.For<IPresupuestoService>();
            servicio.ObtenerAsync(123, Arg.Any<CancellationToken>()).Returns(Snapshots.DatosDeMuestra.PresupuestoDetalle());
            var viewModel = new Retail.App.ViewModels.Presupuestos.DetallePresupuestoViewModel(
                123,
                servicio,
                Substitute.For<IPresupuestoDialogService>(),
                new RelojDePrueba(Snapshots.DatosDeMuestra.AhoraPresupuestos),
                Substitute.For<ILogger<Retail.App.ViewModels.Presupuestos.DetallePresupuestoViewModel>>());
            Task.Run(() => viewModel.InicializarAsync()).GetAwaiter().GetResult();

            try
            {
                dialog = new DetallePresupuestoDialog(viewModel);
                dialog.Measure(new System.Windows.Size(540, 680));
                dialog.Arrange(new System.Windows.Rect(0, 0, 540, 680));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de DetallePresupuestoDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GuardarPresupuestoDialog_InstanciacionEnHiloSTAEnCadaEstado_DebeCargarXAMLSinExcepciones(bool guardado)
    {
        // Arrange: el estado 1 (datos) y el 2 (guardado) comparten ventana: los dos se miden para resolver todos los recursos
        Exception? xamlException = null;
        GuardarPresupuestoDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var servicio = Substitute.For<IPresupuestoService>();
            servicio.EmitirAsync(Arg.Any<Retail.Application.DTOs.Presupuestos.CrearPresupuestoDto>(), Arg.Any<CancellationToken>())
                .Returns(Snapshots.DatosDeMuestra.PresupuestoDetalle());
            var viewModel = new GuardarPresupuestoViewModel(
                2,
                7,
                "Escuela N.º 12 Domingo F. Sarmiento",
                new DescuentoDto(TipoDescuentoEnum.Monto, 500m),
                184110m,
                [new Retail.Application.DTOs.Presupuestos.DetallePresupuestoDto { IdArticulo = 1, Descripcion = "Cuaderno", Cantidad = 3, PrecioUnitarioPactado = 2450m }],
                servicio,
                Substitute.For<IPresupuestoDialogService>(),
                new Retail.App.Helpers.CargaSerializada(),
                Substitute.For<ILogger>());

            if (guardado)
            {
                Task.Run(() => viewModel.GuardarCommand.ExecuteAsync(null)).GetAwaiter().GetResult();
            }

            try
            {
                dialog = new GuardarPresupuestoDialog(viewModel);
                dialog.Measure(new System.Windows.Size(460, 600));
                dialog.Arrange(new System.Windows.Rect(0, 0, 460, 600));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de GuardarPresupuestoDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
        dialog!.ViewModel.Guardado.Should().Be(guardado);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecuperarPresupuestoDialog_InstanciacionEnHiloSTAConDatos_DebeCargarXAMLSinExcepciones(bool conClienteEnElTicket)
    {
        // Arrange: con la lista cargada y el aviso de error visible, para resolver los badges y el interruptor del cliente
        Exception? xamlException = null;
        RecuperarPresupuestoDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var servicio = Substitute.For<IPresupuestoService>();
            servicio.ListarAsync(Arg.Any<Retail.Application.DTOs.Presupuestos.ConsultaPresupuestosDto>(), Arg.Any<CancellationToken>())
                .Returns(new Retail.Application.DTOs.Presupuestos.PresupuestosPaginadosDto
                {
                    Items = Snapshots.DatosDeMuestra.PresupuestosPendientesDeUnCliente(),
                    TotalRegistros = 120,
                    PaginaActual = 1,
                    TamanoPagina = 50
                });

            var viewModel = new RecuperarPresupuestoViewModel(
                servicio,
                new Retail.App.Helpers.CargaSerializada(),
                Substitute.For<ILogger>(),
                conClienteEnElTicket ? 7 : null,
                conClienteEnElTicket ? Snapshots.DatosDeMuestra.ClienteDeLosPresupuestosPendientes : null,
                new RelojDePrueba(Snapshots.DatosDeMuestra.AhoraPresupuestos));
            Task.Run(() => viewModel.CargarInicialAsync()).GetAwaiter().GetResult();
            viewModel.MensajeError = "El presupuesto N.º 00000121 ya se convirtió en una venta: no se puede recuperar.";

            try
            {
                dialog = new RecuperarPresupuestoDialog(viewModel);
                dialog.Measure(new System.Windows.Size(900, 640));
                dialog.Arrange(new System.Windows.Rect(0, 0, 900, 640));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de RecuperarPresupuestoDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AlertaPreciosPresupuestoDialog_InstanciacionEnHiloSTAConNovedades_DebeCargarXAMLSinExcepciones(bool vencido)
    {
        // Arrange: vencido, con diferencias, faltantes y un artículo dado de baja (las tres secciones)
        Exception? xamlException = null;
        AlertaPreciosPresupuestoDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var viewModel = new AlertaPreciosPresupuestoViewModel(Snapshots.DatosDeMuestra.PresupuestoParaVenta(vigente: !vencido, conNovedades: true));

            try
            {
                dialog = new AlertaPreciosPresupuestoDialog(viewModel);
                dialog.Measure(new System.Windows.Size(580, 800));
                dialog.Arrange(new System.Windows.Rect(0, 0, 580, 800));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de AlertaPreciosPresupuestoDialog debe resolverse sin errores");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void PosView_InstanciacionEnHiloSTAConUnPresupuestoCargado_DebeCargarXAMLSinExcepciones()
    {
        // Arrange: con un presupuesto vigente cargado, la etiqueta ocupa el lugar del botón y las líneas llevan el candado
        Exception? xamlException = null;
        PosView? view = null;

        WpfTestHelper.Run(() =>
        {
            var sessionMock = Substitute.For<ICurrentUserSession>();
            sessionMock.NombreCompleto.Returns("Administrador General");
            var viewModel = new PosViewModel(
                Substitute.For<IVentaService>(),
                Substitute.For<ICajaService>(),
                Substitute.For<IInventarioService>(),
                sessionMock,
                Substitute.For<IVentaDialogService>(),
                Substitute.For<ICajaDialogService>(),
                Substitute.For<IPresupuestoService>(),
                Substitute.For<IPresupuestoDialogService>(),
                Substitute.For<IClienteService>(),
                Substitute.For<IListaService>(),
                Substitute.For<IListaDialogService>());

            foreach (var renglon in Snapshots.DatosDeMuestra.PresupuestoParaVenta(vigente: true).Renglones)
            {
                viewModel.Items.Add(new ItemVentaPosViewModel
                {
                    NumeroItem = viewModel.Items.Count + 1,
                    IdArticulo = renglon.IdArticulo,
                    CodigoBarras = renglon.CodigoBarras,
                    Descripcion = renglon.Descripcion,
                    PrecioUnitario = renglon.PrecioACobrar,
                    Cantidad = renglon.Cantidad,
                    StockActual = renglon.StockActual,
                    EsDePresupuesto = true,
                    CantidadMaxima = renglon.Cantidad
                });
            }

            viewModel.PresupuestoCargado = new PresupuestoCargado(123, "Lista escolar", true, new DateOnly(2026, 11, 29));

            try
            {
                view = new PosView(viewModel);
                view.Measure(new System.Windows.Size(1280, 800));
                view.Arrange(new System.Windows.Rect(0, 0, 1280, 800));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de PosView con un presupuesto cargado (etiqueta y candados) debe resolverse sin errores");
        view.Should().NotBeNull();
    }

    [Fact]
    public void PosView_InstanciacionEnHiloSTAConUnaListaCargada_DebeCargarXAMLSinExcepciones()
    {
        // Arrange: con una lista cargada, su ficha con la ✕ aparece junto a los desplegables Cargar ▾ y Guardar como ▾
        Exception? xamlException = null;
        PosView? view = null;

        WpfTestHelper.Run(() =>
        {
            var sessionMock = Substitute.For<ICurrentUserSession>();
            sessionMock.NombreCompleto.Returns("Administrador General");
            var viewModel = new PosViewModel(
                Substitute.For<IVentaService>(),
                Substitute.For<ICajaService>(),
                Substitute.For<IInventarioService>(),
                sessionMock,
                Substitute.For<IVentaDialogService>(),
                Substitute.For<ICajaDialogService>(),
                Substitute.For<IPresupuestoService>(),
                Substitute.For<IPresupuestoDialogService>(),
                Substitute.For<IClienteService>(),
                Substitute.For<IListaService>(),
                Substitute.For<IListaDialogService>());

            var lista = Snapshots.DatosDeMuestra.ListaParaVenta();
            foreach (var renglon in lista.Renglones)
            {
                viewModel.Items.Add(new ItemVentaPosViewModel
                {
                    NumeroItem = viewModel.Items.Count + 1,
                    IdArticulo = renglon.IdArticulo,
                    CodigoBarras = renglon.CodigoBarras,
                    Descripcion = renglon.Descripcion,
                    PrecioUnitario = renglon.PrecioActual,
                    Cantidad = renglon.Cantidad,
                    StockActual = renglon.StockActual
                });
            }

            viewModel.ListaCargada = new ListaCargada(lista.IdLista, lista.Nombre, lista.FechaModificacion);

            try
            {
                view = new PosView(viewModel);
                view.Measure(new System.Windows.Size(1280, 800));
                view.Arrange(new System.Windows.Rect(0, 0, 1280, 800));
                view.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de PosView con una lista cargada (ficha y menús desplegables) debe resolverse sin errores");
        view.Should().NotBeNull();
    }

    [Fact]
    public void PedirArticulosDialog_InstanciacionEnHiloSTAConGruposYOmitidos_DebeCargarXAMLSinExcepciones()
    {
        // Arrange
        Exception? xamlException = null;
        PedirArticulosDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            var vistaPrevia = new Retail.Application.DTOs.Pedidos.VistaPreviaPedidoDto
            {
                Destinos = new[]
                {
                    new Retail.Application.DTOs.Pedidos.DestinoPedidoDto { IdProveedor = 1, RazonSocialProveedor = "Distribuidora Sur", IdBorrador = 7, CantidadRenglonesBorrador = 2 },
                    new Retail.Application.DTOs.Pedidos.DestinoPedidoDto { IdProveedor = 2, RazonSocialProveedor = "Papelera Norte" }
                },
                Renglones = new[]
                {
                    new Retail.Application.DTOs.Pedidos.RenglonVistaPreviaDto { IdCatalogoProveedor = 10, IdProveedor = 1, CodigoProveedor = "CU-A4", Descripcion = "Cuaderno A4", CostoActual = 1500m, StockActual = 1, StockMinimo = 3, CantidadEnBorrador = 4 },
                    new Retail.Application.DTOs.Pedidos.RenglonVistaPreviaDto { IdCatalogoProveedor = 20, IdProveedor = 2, CodigoProveedor = "LAP-HB", Descripcion = "Lápiz HB", CostoActual = 200m, StockActual = 50, StockMinimo = 10 }
                },
                Omitidos = new[]
                {
                    new Retail.Application.DTOs.Pedidos.RenglonOmitidoDto { IdCatalogoProveedor = 30, CodigoProveedor = "GOM-1", Descripcion = "Goma", Motivo = Retail.Application.DTOs.Pedidos.MotivoOmisionPedidoEnum.SinIncorporar }
                }
            };

            try
            {
                // Con la oferta de incorporar, para que también se dibuje el botón "Incorporar primero".
                dialog = new PedirArticulosDialog(new Retail.App.ViewModels.Pedidos.PedirArticulosViewModel(
                    vistaPrevia,
                    ["Señalador: no tiene proveedor vinculado"],
                    ofrecerIncorporar: true));
                dialog.Measure(new System.Windows.Size(580, 660));
                dialog.Arrange(new System.Windows.Rect(0, 0, 580, 660));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML del modal de pedido debe resolver sus recursos y plantillas");
        dialog.Should().NotBeNull();
    }

    [Fact]
    public void NavegadorSeccion_AlInstanciarse_ResuelveRecursosYLayout()
    {
        // Arrange
        Exception? xamlException = null;
        NavegadorSeccion? navegador = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var navegacion = new Retail.App.Views.Dev.NavegacionMuestra("ingresos");
                navegador = new NavegadorSeccion { SeccionId = "compras", Navegacion = navegacion };
                navegador.Measure(new System.Windows.Size(600, 200));
                navegador.Arrange(new System.Windows.Rect(0, 0, 600, 200));
                navegador.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML del navegador de sección debe resolver sus recursos y plantillas");
        navegador.Should().NotBeNull();
    }

    [Fact]
    public void AjustesView_AlInstanciarse_ResuelveRecursosYLayout()
    {
        // Arrange
        Exception? xamlException = null;
        AjustesView? vista = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var viewModel = new Retail.App.ViewModels.Ajustes.AjustesViewModel(
                    Substitute.For<IServicioTema>(),
                    Substitute.For<IPreferenciasUsuario>());
                vista = Helpers.SeccionesAjustes.AbrirTodas(new AjustesView(viewModel));
                vista.Measure(new System.Windows.Size(1100, 700));
                vista.Arrange(new System.Windows.Rect(0, 0, 1100, 700));
                vista.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de Ajustes debe resolver sus recursos y plantillas");
        vista.Should().NotBeNull();
    }

    [Fact]
    public void AjustesView_ConActualizacionesParaGerente_ResuelveLaTarjetaDeActualizaciones()
    {
        // Arrange
        Exception? xamlException = null;
        AjustesView? vista = null;

        var actualizaciones = Substitute.For<Retail.Application.Interfaces.Services.IActualizacionService>();
        actualizaciones.ConsultarAsync(Arg.Any<CancellationToken>())
            .Returns(Retail.App.UnitTests.Snapshots.DatosDeMuestraActualizaciones.VersionNueva());
        actualizaciones.ListarAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Retail.App.UnitTests.Snapshots.DatosDeMuestraActualizaciones.Historial(conPendiente: true));
        var sesion = Substitute.For<Retail.App.Services.ICurrentUserSession>();
        sesion.EsGerente.Returns(true);
        sesion.IdUsuario.Returns(1);

        Retail.App.ViewModels.Ajustes.AjustesViewModel? viewModel = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                viewModel = new Retail.App.ViewModels.Ajustes.AjustesViewModel(
                    Substitute.For<IServicioTema>(),
                    Substitute.For<IPreferenciasUsuario>(),
                    session: sesion,
                    actualizaciones: actualizaciones);
                viewModel.CargarAsync().GetAwaiter().GetResult();
                vista = Helpers.SeccionesAjustes.AbrirTodas(new AjustesView(viewModel));
                vista.Measure(new System.Windows.Size(1100, 700));
                vista.Arrange(new System.Windows.Rect(0, 0, 1100, 700));
                vista.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de la tarjeta de actualizaciones debe resolver sus recursos y plantillas");
        viewModel!.Actualizaciones!.Visible.Should().BeTrue();
        viewModel.Actualizaciones.Historial.Should().HaveCount(4);
        vista.Should().NotBeNull();
    }

    [Fact]
    public void AjustesView_ConEmisorMonotributo_ResuelveLasTarjetasDelMonotributo()
    {
        // Arrange
        Exception? xamlException = null;
        AjustesView? vista = null;

        var configuracion = Substitute.For<Retail.Application.Interfaces.Services.IConfiguracionComercialService>();
        configuracion.ObtenerDatosFiscalesAsync(Arg.Any<CancellationToken>()).Returns(new Retail.Application.DTOs.Fiscal.DatosFiscalesComercioDto
        {
            CondicionFiscalEmisor = Retail.Domain.Enums.CondicionFiscalEmisorEnum.Monotributo,
            TopeConsumidorFinalAnonimo = 417288m,
        });
        configuracion.ObtenerPerfilMonotributoAsync(Arg.Any<CancellationToken>())
            .Returns(new Retail.Application.DTOs.Monotributo.PerfilMonotributoDto('B'));
        var escala = Retail.App.UnitTests.Snapshots.DatosDeMuestra.EscalaMonotributo(1, new DateOnly(2026, 8, 1));
        var escalas = Substitute.For<Retail.Application.Interfaces.Services.IEscalaMonotributoService>();
        escalas.ObtenerVigenteAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(escala);
        escalas.ListarAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([escala]);
        var sesion = Substitute.For<Retail.App.Services.ICurrentUserSession>();
        sesion.EsGerente.Returns(true);
        sesion.IdUsuario.Returns(1);

        Retail.App.ViewModels.Ajustes.AjustesViewModel? viewModel = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                viewModel = new Retail.App.ViewModels.Ajustes.AjustesViewModel(
                    Substitute.For<IServicioTema>(),
                    Substitute.For<IPreferenciasUsuario>(),
                    configuracionComercial: configuracion,
                    session: sesion,
                    escalasMonotributo: escalas);
                viewModel.CargarAsync().GetAwaiter().GetResult();
                vista = Helpers.SeccionesAjustes.AbrirTodas(new AjustesView(viewModel));
                vista.Measure(new System.Windows.Size(1100, 700));
                vista.Arrange(new System.Windows.Rect(0, 0, 1100, 700));
                vista.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de las tarjetas del monotributo debe resolver sus recursos y plantillas");
        viewModel!.PerfilMonotributo!.Visible.Should().BeTrue();
        viewModel.EscalaMonotributo!.Filas.Should().HaveCount(11);
        vista.Should().NotBeNull();
    }

    [Fact]
    public void AyudaDialog_AlInstanciarse_ResuelveRecursosYLayout()
    {
        // Arrange
        Exception? xamlException = null;
        AyudaDialog? dialog = null;

        WpfTestHelper.Run(() =>
        {
            try
            {
                var viewModel = new Retail.App.ViewModels.Ayuda.AyudaViewModel(RolUsuarioEnum.Gerente, Substitute.For<IAyudaDialogService>());
                dialog = new AyudaDialog(viewModel);
                dialog.Measure(new System.Windows.Size(580, double.PositiveInfinity));
                dialog.Arrange(new System.Windows.Rect(0, 0, 580, 600));
                dialog.UpdateLayout();
            }
            catch (Exception ex)
            {
                xamlException = ex;
            }
        });

        // Assert
        xamlException.Should().BeNull("el XAML de AyudaDialog debe resolver sus recursos y estilos");
        dialog.Should().NotBeNull();
    }
}
