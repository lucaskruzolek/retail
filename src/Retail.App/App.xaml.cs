using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Retail.App.Helpers;
using Retail.App.Services;
using Retail.App.Views.Dialogs;
using Retail.Application;
using Retail.Application.DTOs.Sistema;
using Retail.Application.Interfaces.Services;
using Retail.Infrastructure;
using Retail.Infrastructure.Configuracion;
using Retail.Infrastructure.ExternalServices.ArcaSdk;
using Retail.Infrastructure.Logging;
using Serilog;

namespace Retail.App;

public partial class App : System.Windows.Application
{
    private readonly IHost _host;

    /// <summary>
    /// Acceso al proveedor de servicios de inyección de dependencias para resolución desacoplada en arneses de desarrollo.
    /// </summary>
    public static IServiceProvider Services => ((App)Current)._host.Services;

    public App()
    {
        // 1. Inicialización temprana de Serilog (Bootstrap Logger)
        // Los registros van a %LOCALAPPDATA%\Retail POS\logs (nunca junto al ejecutable en Program Files).
        var logFilePath = Path.Combine(UbicacionDeLogs.Directorio(), "retail-.log");

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .Enrich.FromLogContext()
            .WriteTo.Console(formatProvider: CultureInfo.InvariantCulture)
            .WriteTo.File(
                path: logFilePath,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 31,
                formatProvider: CultureInfo.InvariantCulture,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
            .CreateLogger();

        Log.Information("Iniciando Retail POS");

        // Seleccionar todo el texto al entrar a cualquier cuadro de texto (comportamiento global de la UI).
        SeleccionTextoHelper.Registrar();

        // 2. Conectar manejadores globales de excepciones no controladas (Etapa 0.8)
        DispatcherUnhandledException += App_DispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;

        // 3. Construcción del Generic Host integrado con Serilog
        _host = Host.CreateDefaultBuilder()
            .UseSerilog()
            // La configuración se lee junto al ejecutable, como en Retail.Cli: CreateDefaultBuilder ya carga appsettings.json
            // antes que las variables de entorno, así que una variable siempre tiene prioridad sobre el archivo.
            .UseContentRoot(AppContext.BaseDirectory)
            // Configuración propia de esta PC (MT-7): %ProgramData%\Retail\appsettings.local.json, después de appsettings.json y
            // antes de las variables de entorno (que siguen ganando).
            .ConfigureAppConfiguration((_, configuracion) => configuracion.AgregarConfiguracionLocal())
            // Validación de ciclos de vida: si un servicio Scoped (por ejemplo, el DbContext) se resuelve
            // desde el proveedor raíz, la app falla al arrancar en lugar de compartir el contexto en silencio (H-19).
            .UseDefaultServiceProvider(options =>
            {
                options.ValidateScopes = true;
                options.ValidateOnBuild = true;
            })
            .ConfigureServices((context, services) => RegistrarServicios(services, context.Configuration))
            .Build();
    }

    /// <summary>
    /// Registra todas las capas y los componentes de UI. Es público y estático para que las pruebas validen
    /// la configuración real de inyección de dependencias sin instanciar la aplicación WPF.
    /// </summary>
    /// <remarks>
    /// Ciclos de vida (H-19): el Shell (MainWindow, MainViewModel, navegación y sesión) es Singleton (Ley 10).
    /// Cada pantalla se resuelve en su propio scope (<see cref="NavigationService"/>), y los servicios de
    /// diálogo son Scoped para que un modal use el mismo DbContext que la pantalla que lo abre.
    /// </remarks>
    public static void RegistrarServicios(IServiceCollection services, IConfiguration configuration)
    {
        // Inyección de capas del Clean Monolith
        services.AddApplicationServices();
        services.AddInfrastructureServices(configuration);

        // Sidecar fiscal (FE-24): solo la App lo lanza al iniciar y lo detiene al salir; Retail.Cli no lo registra.
        services.AddSidecarFiscal(configuration);

        // Sesión de Usuario y Navegación Desacoplada (Módulo 1.1)
        services.AddSingleton<Retail.App.Services.ICurrentUserSession, Retail.App.Services.CurrentUserSession>();
        services.AddSingleton<Retail.App.Services.INavigationService, Retail.App.Services.NavigationService>();
        services.AddTransient<Retail.App.ViewModels.Auth.LoginViewModel>();
        services.AddTransient<Retail.App.Views.Auth.LoginWindow>();
        services.AddSingleton<Retail.App.ViewModels.MainViewModel>();
        services.AddSingleton<MainWindow>();
        services.AddSingleton<Retail.App.Services.IConfirmacionesAvisoRestauracion>(_ =>
            new Retail.App.Services.ConfirmacionesAvisoRestauracionEnArchivo(
                Retail.App.Services.ConfirmacionesAvisoRestauracionEnArchivo.RutaPorDefecto()));

        // Identidad de la terminal al arrancar (MT-1): la verificación es Singleton y abre su propio scope; el ViewModel y el
        // diálogo de activación son Transient, como los demás diálogos.
        services.AddSingleton<Retail.App.Services.IDialogosArranqueTerminal, Retail.App.Services.DialogosArranqueTerminal>();
        services.AddSingleton<Retail.App.Services.VerificacionTerminalArranque>();
        services.AddTransient<Retail.App.ViewModels.Terminales.ActivarTerminalViewModel>();

        // Sesión única, latido y aviso de mantenimiento (MT-3, MT-6, MT-12): todos Singleton; el latido abre un scope por pulso.
        services.AddSingleton<Retail.App.Services.InstanciaUnica>();
        services.AddSingleton<Retail.App.Services.IAvisosSesion, Retail.App.Services.AvisosSesion>();
        services.AddSingleton<Retail.App.Services.InicioSesionUnica>();
        services.AddSingleton<Retail.App.Services.EstadoMantenimiento>();
        services.AddSingleton<Retail.App.Services.IEstadoMantenimiento>(
            proveedor => proveedor.GetRequiredService<Retail.App.Services.EstadoMantenimiento>());
        services.AddSingleton<Retail.App.Services.LatidoSesion>();
        services.AddTransient<Retail.App.Views.Dialogs.ActivarTerminalDialog>();

        // Cierre ordenado y actualización forzada (AU-20): Singleton, como el Shell que los usa.
        services.AddSingleton<Retail.App.Services.CierreOrdenado>();
        services.AddSingleton<Retail.App.Services.VigiaActualizacion>();
        services.AddSingleton<Retail.App.Services.EsperaActualizacion>();
        services.AddSingleton<Retail.App.Services.PresentadorCierre>();
        services.AddSingleton<Retail.App.Services.AvisoVersionNueva>();

        // Avisos flotantes no bloqueantes: Singleton, porque deben sobrevivir al scope de la pantalla que los emite.
        services.AddSingleton<Retail.App.Services.IAvisoFlotanteService, Retail.App.Services.AvisoFlotanteService>();

        // Listas y presupuestos creados en la nube: Singleton, abre un scope por importación
        services.AddSingleton<Retail.App.Services.ISincronizacionNube, Retail.App.Services.SincronizacionNube>();

        // Ajustes y tema visual claro/oscuro
        services.AddSingleton<Retail.App.Services.IPreferenciasUsuario>(proveedor =>
            new Retail.App.Services.PreferenciasUsuario(
                Retail.App.Services.PreferenciasUsuario.RutaPorDefecto(),
                proveedor.GetService<Microsoft.Extensions.Logging.ILogger<Retail.App.Services.PreferenciasUsuario>>()));
        services.AddSingleton<Retail.App.Services.IServicioTema, Retail.App.Services.ServicioTema>();
        services.AddSingleton<Retail.App.Services.IActualizacionDialogService, Retail.App.Services.ActualizacionDialogService>();
        services.AddTransient<Retail.App.ViewModels.Ajustes.AjustesViewModel>();
        services.AddTransient<Retail.App.Views.Pages.AjustesView>();

        // Ayuda, soporte y manual de usuario
        // El servicio crea el diálogo y su ViewModel con el rol de la sesión, como los demás diálogos simples.
        services.AddSingleton<Retail.App.Services.IAyudaDialogService, Retail.App.Services.AyudaDialogService>();

        // Navegación por secciones: el menú lateral, los selectores de sección y los atajos comparten estado y política
        services.AddSingleton<Retail.App.Navegacion.EstadoNavegacion>();
        services.AddSingleton<Retail.App.Navegacion.NavegacionSecciones>();
        services.AddSingleton<Retail.App.Navegacion.INavegacionSecciones>(
            proveedor => proveedor.GetRequiredService<Retail.App.Navegacion.NavegacionSecciones>());

        // Vistas de Desarrollo
        services.AddTransient<Retail.App.Views.Dev.StyleGalleryView>();

        // Operadores y Usuarios (Módulo 1.2)
        services.AddScoped<Retail.App.Services.IUsuarioDialogService, Retail.App.Services.UsuarioDialogService>();
        services.AddTransient<Retail.App.ViewModels.Usuarios.UsuariosViewModel>();
        services.AddTransient<Retail.App.Views.Pages.UsuariosView>();

        // Respaldos y Restauración (Track 6.3)
        services.AddScoped<Retail.App.Services.IBackupDialogService, Retail.App.Services.BackupDialogService>();
        services.AddSingleton<Retail.App.Services.IReinicioAplicacion, Retail.App.Services.ReinicioAplicacion>();
        services.AddTransient<Retail.App.Services.OrquestadorMantenimiento>();
        services.AddTransient<Retail.App.ViewModels.Backups.BackupViewModel>();
        services.AddTransient<Retail.App.Views.Pages.BackupView>();

        // Tablero Gerencial y Reportes (Track 6.4)
        services.AddScoped<Retail.App.Services.IReporteDialogService, Retail.App.Services.ReporteDialogService>();
        services.AddTransient<Retail.App.ViewModels.Reportes.DashboardViewModel>();
        services.AddTransient<Retail.App.Views.Pages.DashboardView>();
        services.AddTransient<Retail.App.ViewModels.Reportes.ComprasFacturacionViewModel>();
        services.AddTransient<Retail.App.ViewModels.Reportes.MonitorMonotributoViewModel>();

        // Artículos y Catálogo (Módulo 2.1)
        services.AddScoped<Retail.App.Services.IArticuloDialogService, Retail.App.Services.ArticuloDialogService>();
        services.AddTransient<Retail.App.ViewModels.Articulos.ArticulosViewModel>();
        services.AddTransient<Retail.App.ViewModels.Articulos.SeleccionarCatalogoProveedorModalViewModel>();
        services.AddTransient<Retail.App.Views.Pages.ArticulosView>();
        services.AddScoped<Retail.App.Services.IClasificacionDialogService, Retail.App.Services.ClasificacionDialogService>();
        services.AddTransient<Retail.App.ViewModels.Articulos.ClasificacionFormViewModel>();
        services.AddTransient<Retail.App.Views.Dialogs.ClasificacionFormDialog>();
        services.AddTransient<Retail.App.ViewModels.Articulos.AdministrarClasificacionViewModel>();
        services.AddTransient<Retail.App.Views.Dialogs.AdministrarClasificacionDialog>();
        services.AddTransient<Retail.App.Views.Dialogs.SeleccionarCatalogoProveedorModalDialog>();

        services.AddScoped<Retail.App.Services.IClienteDialogService, Retail.App.Services.ClienteDialogService>();
        services.AddTransient<Retail.App.ViewModels.Clientes.ClientesViewModel>();
        services.AddTransient<Retail.App.ViewModels.Clientes.ClienteFormViewModel>();
        services.AddTransient<Retail.App.Views.Pages.ClientesView>();

        // Proveedores y Catálogos de Proveedores (Módulo 2.2)
        services.AddScoped<Retail.App.Services.IProveedorDialogService, Retail.App.Services.ProveedorDialogService>();
        services.AddTransient<Retail.App.ViewModels.Proveedores.ProveedoresViewModel>();
        services.AddTransient<Retail.App.ViewModels.Proveedores.ImportadorCatalogosViewModel>();
        services.AddTransient<Retail.App.ViewModels.Proveedores.EquivalenciasProveedorViewModel>();
        services.AddTransient<Retail.App.ViewModels.Proveedores.AsociarValoresCatalogoViewModel>();
        services.AddTransient<Retail.App.Views.Pages.ProveedoresView>();
        services.AddTransient<Retail.App.Views.Pages.ImportadorCatalogosView>();
        services.AddTransient<Retail.App.Views.Dialogs.IncorporarArticulosModalDialog>();
        services.AddTransient<Retail.App.ViewModels.Proveedores.IncorporarArticulosModalViewModel>();
        services.AddTransient<Retail.App.Views.Dialogs.ImportarPlanillaDialog>();
        services.AddTransient<Retail.App.ViewModels.Proveedores.ImportarPlanillaViewModel>();
        services.AddTransient<Retail.App.Views.Dialogs.ProveedorFormDialog>();
        services.AddTransient<Retail.App.ViewModels.Proveedores.ProveedorFormViewModel>();
        services.AddTransient<Retail.App.Views.Dialogs.VincularArticuloModalDialog>();
        services.AddTransient<Retail.App.ViewModels.Proveedores.VincularArticuloModalViewModel>();
        services.AddTransient<Retail.App.Views.Dialogs.NuevoItemCatalogoDialog>();
        services.AddTransient<Retail.App.ViewModels.Proveedores.NuevoItemCatalogoViewModel>();
        services.AddTransient<Retail.App.ViewModels.Proveedores.EditarItemCatalogoViewModel>();
        // Gastos del negocio (G-1 a G-9)
        services.AddScoped<Retail.App.Services.IGastoDialogService, Retail.App.Services.GastoDialogService>();
        services.AddTransient<Retail.App.ViewModels.Gastos.GastosViewModel>();
        services.AddTransient<Retail.App.ViewModels.Gastos.GastoFormViewModel>();
        services.AddTransient<Retail.App.Views.Pages.GastosView>();
        services.AddTransient<Retail.App.Views.Dialogs.GastoFormDialog>();
        // Punto de Venta y Mostrador (Módulo 4.1)
        services.AddScoped<Retail.App.Services.IVentaDialogService, Retail.App.Services.VentaDialogService>();
        services.AddTransient<Retail.App.ViewModels.Ventas.PosViewModel>();
        services.AddTransient<Retail.App.Views.Pages.PosView>();
        services.AddTransient<Retail.App.Views.Pages.CajaView>();
        services.AddTransient<Retail.App.ViewModels.Caja.CajaViewModel>();
        // Registro de la Vista de Compras y su ViewModel(Módulo 4.2)
        services.AddTransient<Retail.App.Views.Pages.ComprasView>();
        services.AddTransient<Retail.App.ViewModels.Compras.ComprasViewModel>();
        services.AddScoped<Retail.App.Services.ICompraDialogService, Retail.App.Services.CompraDialogService>();
        services.AddTransient<ICajaDialogService, CajaDialogService>();

        // Pedidos a Proveedores (Track 4.3, L2a-1 y L2a-2)
        services.AddScoped<Retail.App.Services.IPedidoDialogService, Retail.App.Services.PedidoDialogService>();
        services.AddTransient<Retail.App.ViewModels.Pedidos.FlujoPedirArticulos>();
        services.AddTransient<Retail.App.ViewModels.Pedidos.PedidosViewModel>();
        services.AddTransient<Retail.App.Views.Pages.PedidosView>();

        // Presupuestos (Módulo 5.1, P4): mismos tiempos de vida que Pedidos
        services.AddScoped<Retail.App.Services.IPresupuestoDialogService, Retail.App.Services.PresupuestoDialogService>();
        services.AddTransient<Retail.App.ViewModels.Presupuestos.PresupuestosViewModel>();
        services.AddTransient<Retail.App.Views.Pages.PresupuestosView>();

        // Listas de artículos (Módulo 5.3, L4): mismos tiempos de vida que Presupuestos
        services.AddScoped<Retail.App.Services.IListaDialogService, Retail.App.Services.ListaDialogService>();
        services.AddTransient<Retail.App.ViewModels.Listas.ListasViewModel>();
        services.AddTransient<Retail.App.Views.Pages.ListasView>();

        // Pantalla Ventas (Módulo 5.5, V5): mismos tiempos de vida que Listas y la Consola fiscal
        services.AddTransient<Retail.App.ViewModels.Ventas.VentasViewModel>();
        services.AddTransient<Retail.App.Views.Pages.VentasView>();

        // Consola Fiscal (Módulo 5.2, F5): solo el Gerente; sus servicios son Scoped, así que vive en el scope de la pantalla
        services.AddTransient<Retail.App.ViewModels.Fiscal.ConsolaFiscalViewModel>();
        services.AddTransient<Retail.App.Views.Pages.ConsolaFiscalView>();

        // Módulos en Construcción (Cortesía informativa de Roadmap)

        services.AddTransient<Retail.App.Views.Pages.ModuloEnConstruccionView>();
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Una sola instancia por PC (MT-2): se decide antes de arrancar el host, así la segunda copia no toca la base.
        var instanciaUnica = _host.Services.GetRequiredService<InstanciaUnica>();
        var esperaReinicio = e.Args.Contains(ReinicioAplicacion.Argumento) ? CierreOrdenado.EsperaTotal : TimeSpan.Zero;
        if (!instanciaUnica.TryAdquirir(esperaReinicio))
        {
            if (!instanciaUnica.SenalarInstanciaExistente())
            {
                MessageBox.Show(
                    "Retail ya está abierto en otra sesión de Windows de esta PC. Ciérrelo allí antes de abrirlo acá.",
                    "Retail POS - Aviso",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }

            Shutdown();
            return;
        }

        instanciaUnica.EscucharActivacion(ActivadorVentana.TraerAlFrente);

        // Control explícito de apagado durante la secuencia de autenticación
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        // Aplicar paleta Carmín / Borravino (#9D0F33) a todos los controles nativos de WPF-UI
        Wpf.Ui.Appearance.ApplicationAccentColorManager.Apply(
            System.Windows.Media.Color.FromRgb(0x9D, 0x0F, 0x33),
            Wpf.Ui.Appearance.ApplicationTheme.Light);

        // Tema guardado por el usuario (claro u oscuro), aplicado antes de mostrar el login
        _host.Services.GetRequiredService<Retail.App.Services.IServicioTema>().AplicarGuardado();

        await _host.StartAsync();

        // Verificación de la base (RF-23): la aplicación ya no migra ni siembra datos al arrancar. Si el esquema
        // no está al día o no hay un Gerente, informa qué comando de Retail.Cli ejecutar y no abre el login.
        EstadoSistemaDto estadoSistema;
        using (var scope = _host.Services.CreateScope())
        {
            estadoSistema = await scope.ServiceProvider.GetRequiredService<IEstadoSistemaService>().ObtenerEstadoAsync();
        }

        // El servidor está migrando: se espera a que termine en lugar de abrir el login (AU-20).
        var espera = _host.Services.GetRequiredService<EsperaActualizacion>();
        if (estadoSistema.Esquema.PuedeConectar && await espera.ServidorAplicandoAsync())
        {
            await _host.Services.GetRequiredService<PresentadorCierre>().CerrarYEsperarActualizacionAsync();
            return;
        }

        // El servidor ya se actualizó y esta PC todavía no: se le pide a la tarea que instale la versión ahora. Si no se puede,
        // sigue el diagnóstico de siempre.
        if (estadoSistema.Esquema.MigracionesDesconocidas.Count > 0
            && !e.Args.Contains(PresentadorCierre.ArgumentoTrasActualizar)
            && _host.Services.GetRequiredService<Retail.Application.Interfaces.Infrastructure.ITareaActualizacion>().Solicitar())
        {
            await _host.Services.GetRequiredService<PresentadorCierre>().CerrarYEsperarActualizacionAsync();
            return;
        }

        var diagnostico = MensajeEstadoSistema.Describir(estadoSistema);
        if (diagnostico.Bloquea)
        {
            Log.Warning("Arranque bloqueado por el estado de la base: {Mensaje}", diagnostico.Mensaje);
            new Retail.App.Views.Dialogs.DiagnosticoArranqueDialog(diagnostico).ShowDialog();
            Shutdown();
            return;
        }

        if (diagnostico.Mensaje is not null)
        {
            MessageBox.Show(diagnostico.Mensaje, "Retail POS - Aviso", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // Flujo de autenticación obligatorio de inicio (RF-01)
        var session = _host.Services.GetRequiredService<Retail.App.Services.ICurrentUserSession>();

        // El login tiene su propio scope (y su propio DbContext), que se descarta al cerrarse la ventana (H-19).
        bool? loginExitoso;
        using (var scopeLogin = _host.Services.CreateScope())
        {
            var loginWindow = scopeLogin.ServiceProvider.GetRequiredService<Retail.App.Views.Auth.LoginWindow>();
            loginExitoso = loginWindow.ShowDialog();
        }

        if (loginExitoso != true || !session.EstaAutenticado)
        {
            Shutdown();
            return;
        }

        // Identidad de la terminal (MT-1): esta PC debe estar activada antes de abrir el shell. Un Gerente puede activarla acá.
        if (!await _host.Services.GetRequiredService<VerificacionTerminalArranque>().EjecutarAsync())
        {
            Shutdown();
            return;
        }

        // Sesión única por usuario (MT-3): si ya está abierta en otra terminal, no se abre el shell. Después arranca el latido.
        if (!await _host.Services.GetRequiredService<InicioSesionUnica>().EjecutarAsync())
        {
            Shutdown();
            return;
        }

        _host.Services.GetRequiredService<LatidoSesion>().Iniciar(
            session.IdUsuario!.Value,
            _host.Services.GetRequiredService<Retail.Application.Interfaces.Infrastructure.ITerminalLocal>().IdTerminal!.Value);

        var mainWindow = _host.Services.GetRequiredService<MainWindow>();
        MainWindow = mainWindow;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        mainWindow.Show();

        _host.Services.GetRequiredService<PresentadorCierre>().VigilarActualizacion();

        // En segundo plano: no demora la apertura y, sin conexión, solo queda en el log.
        _ = _host.Services.GetRequiredService<ISincronizacionNube>().SincronizarAsync();
        _ = _host.Services.GetRequiredService<AvisoVersionNueva>().MostrarSiHayAsync();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _host.Services.GetRequiredService<CierreOrdenado>().OmitirActualizacion = true;
        base.OnSessionEnding(e);
    }

    /// <remarks>
    /// Es síncrono a propósito: WPF no espera a un <c>OnExit</c> asíncrono, y el proceso terminaba en el primer <c>await</c>
    /// sin cerrar la sesión. Si la ventana principal ya hizo el cierre mostrando el progreso, acá no queda nada que esperar.
    /// </remarks>
    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            // Al descartar el host se suelta también la instancia única (Singleton descartable).
            using (_host)
            {
                if (!_host.Services.GetRequiredService<CierreOrdenado>().EjecutarAsync().Wait(CierreOrdenado.EsperaTotal))
                {
                    Log.Warning("El cierre ordenado superó el tiempo máximo: se termina igual.");
                }
            }
        }
        finally
        {
            Log.Information("Cierre ordenado de Retail POS. Purgando buffers de registro.");
            Log.CloseAndFlush();
        }

        base.OnExit(e);
    }

    private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Fatal(e.Exception, "Excepción no controlada capturada en el Dispatcher de UI");

        ShowExceptionDialog(e.Exception, isFatal: false);

        // Marcar como manejada para evitar que WPF aborte el proceso en mostrador
        e.Handled = true;
    }

    private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            Log.Fatal(ex, "Excepción no controlada capturada en AppDomain. IsTerminating: {IsTerminating}", e.IsTerminating);

            if (!Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished)
            {
                Dispatcher.Invoke(() => ShowExceptionDialog(ex, isFatal: e.IsTerminating));
            }
        }
        else
        {
            Log.Fatal("Excepción no controlada capturada en AppDomain: {ExceptionObject}. IsTerminating: {IsTerminating}", e.ExceptionObject, e.IsTerminating);
        }

        // Forzar vaciado de buffers antes de que el runtime de .NET pueda abortar el proceso
        Log.CloseAndFlush();
    }

    private void TaskScheduler_UnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Excepción asíncrona no observada capturada en TaskScheduler");

        // Marcar como observada para evitar escalamiento a crash de proceso en el CLR
        e.SetObserved();
    }

    private bool _isShowingExceptionDialog;

    private void ShowExceptionDialog(Exception ex, bool isFatal)
    {
        if (_isShowingExceptionDialog)
        {
            // Evitar reentrancia o cascada recursiva si la infraestructura de ventanas está en fallo
            return;
        }

        try
        {
            _isShowingExceptionDialog = true;

            var logFile = Path.Combine(UbicacionDeLogs.Directorio(), $"retail-{DateTime.Now:yyyyMMdd}.log");
            var dialog = new UnhandledExceptionDialog(ex, isFatal, logFile);

            if (MainWindow is { IsVisible: true })
            {
                dialog.Owner = MainWindow;
            }

            dialog.ShowDialog();
        }
        catch (Exception dialogEx)
        {
            Log.Fatal(dialogEx, "Error secundario al intentar desplegar UnhandledExceptionDialog");

            try
            {
                System.Windows.MessageBox.Show(
                    $"Ocurrió un error inesperado:\n\n{ex.Message}\n\nConsulte el archivo de registro en {UbicacionDeLogs.Directorio()}",
                    "Error en Retail POS",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            catch
            {
                // Silenciar fallo de MessageBox para no propagar excepciones anidadas en el Dispatcher
            }
        }
        finally
        {
            _isShowingExceptionDialog = false;
        }
    }
}
