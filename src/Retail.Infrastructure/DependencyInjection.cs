using System.Net.Http.Headers;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Retail.Application.DTOs.Actualizaciones;
using Retail.Application.DTOs.Backups;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Infrastructure.Actualizaciones;
using Retail.Infrastructure.Backups;
using Retail.Infrastructure.Configuracion;
using Retail.Infrastructure.ExternalServices.ArcaSdk;
using Retail.Infrastructure.Hardware;
using Retail.Infrastructure.Nube;
using Retail.Infrastructure.Persistence.Concurrencia;
using Retail.Infrastructure.Persistence.Context;
using Retail.Infrastructure.Persistence.Repositories;
using Retail.Infrastructure.Security;

namespace Retail.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services, IConfiguration configuration)
    {
        // 1. Opciones y servicios de Hardware / Mocks (Etapa 0.5)
        services.Configure<TicketPrinterOptions>(
            configuration.GetSection(TicketPrinterOptions.SectionName));

        services.AddSingleton<ITicketPrinterService, FileDebugTicketPrinterService>();

        // 2. Opciones y cliente fiscal ARCA / AFIP
        var arcaSection = configuration.GetSection(ArcaOptions.SectionName);
        services.Configure<ArcaOptions>(arcaSection);

        var arcaOptions = arcaSection.Get<ArcaOptions>() ?? new ArcaOptions();

        // Presupuesto de tiempo de la emisión en el cobro (FE-11): Aplicación lo recibe como un valor, sin opciones.
        services.AddSingleton(new Retail.Application.Services.PresupuestoEmisionFiscal(
            TimeSpan.FromSeconds(arcaOptions.PresupuestoEmisionSegundos)));

        if (arcaOptions.UseMockArca)
        {
            services.AddSingleton<IArcaClient, MockArcaClient>();
        }
        else
        {
            services.AddHttpClient<IArcaClient, ArcaClient>((serviceProvider, httpClient) =>
            {
                var options = serviceProvider.GetRequiredService<IOptions<ArcaOptions>>().Value;
                httpClient.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
                httpClient.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
            });
        }

        // Identidad de esta PC como terminal (MT-1): archivo local, no la base. Una sola instancia lee el archivo una vez.
        // La ruta es configurable (Terminal:RutaArchivo) para que las pruebas no escriban en ProgramData.
        var rutaTerminal = configuration["Terminal:RutaArchivo"];
        services.AddSingleton<ITerminalLocal>(_ => new Retail.Infrastructure.Terminales.TerminalLocalArchivo(rutaTerminal));

        // 3. Seguridad y Criptografía (BCrypt)
        services.AddSingleton<IPasswordHasher, PasswordHasher>();

        // 4. Persistencia en Entity Framework Core 8 (SQL Server Express)
        // La cadena sale de la configuración en capas (appsettings.json < appsettings.local.json < variables de entorno).
        // Si hay BaseDeDatos:PasswordCifrada se descifra acá, al arrancar: un valor ilegible falla con un mensaje claro (MT-10).
        var connectionString = CadenaDeConexion.Resolver(configuration);

        services.AddDbContext<RetailDbContext>(options =>
        {
            options.UseSqlServer(connectionString);
        });

        services.AddScoped<IRetailDbContext>(sp => sp.GetRequiredService<RetailDbContext>());
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.Configure<Retail.Application.DTOs.Auth.PoliticaBloqueoOptions>(
            configuration.GetSection(Retail.Application.DTOs.Auth.PoliticaBloqueoOptions.SectionName));
        services.AddScoped<IRegistroAccesosService, Retail.Infrastructure.Persistence.Services.RegistroAccesosService>();
        services.AddScoped<ICatalogoProveedorQueryService, Retail.Infrastructure.Persistence.Services.CatalogoProveedorQueryService>();
        services.AddScoped<IArticuloQueryService, Retail.Infrastructure.Persistence.Services.ArticuloQueryService>();
        services.AddScoped<IClasificacionQueryService, Retail.Infrastructure.Persistence.Services.ClasificacionQueryService>();

        // Motor de catalogación (Track 6.6): diccionarios por lote. Sugiere solo con reglas aprobadas (M-45, M-49).
        services.AddScoped<IDiccionariosClasificacionQueryService, Retail.Infrastructure.Persistence.Services.DiccionariosClasificacionQueryService>();
        services.AddScoped<IClienteQueryService, Retail.Infrastructure.Persistence.Services.ClienteQueryService>();
        services.AddScoped<IPedidoQueryService, Retail.Infrastructure.Persistence.Services.PedidoQueryService>();
        services.AddScoped<IPresupuestoQueryService, Retail.Infrastructure.Persistence.Services.PresupuestoQueryService>();
        services.AddScoped<IComprobanteFiscalQueryService, Retail.Infrastructure.Persistence.Services.ComprobanteFiscalQueryService>();
        services.AddScoped<ILiquidacionQueryService, Retail.Infrastructure.Persistence.Services.LiquidacionQueryService>();
        services.AddScoped<IVentaQueryService, Retail.Infrastructure.Persistence.Services.VentaQueryService>();
        services.AddScoped<IListaQueryService, Retail.Infrastructure.Persistence.Services.ListaQueryService>();
        services.AddScoped<ITurnoQueryService, Retail.Infrastructure.Persistence.Services.TurnoQueryService>();
        services.AddScoped<IReporteQueryService, Retail.Infrastructure.Persistence.Services.ReporteQueryService>();
        services.AddScoped<IMonotributoQueryService, Retail.Infrastructure.Persistence.Services.MonotributoQueryService>();
        services.AddScoped<IGastoQueryService, Retail.Infrastructure.Persistence.Services.GastoQueryService>();
        services.AddScoped<IEsquemaBaseDatos, Retail.Infrastructure.Persistence.Services.EsquemaBaseDatos>();

        // Sesión única por usuario y aviso de mantenimiento (MT-3, MT-12): estado técnico fuera del modelo de EF Core.
        services.AddScoped<ISesionesActivas, Retail.Infrastructure.Persistence.Services.SesionesActivasSqlServer>();

        // 5. Copias de seguridad (RF-22): directorio dedicado, motor SQL Server y política de retención.
        services.Configure<BackupOptions>(configuration.GetSection(BackupOptions.SectionName));
        services.AddSingleton<IArchivosBackup, ArchivosBackup>();
        services.AddScoped<IEjecutorBackupBaseDatos, SqlServerEjecutorBackup>();

        // Restauración (D-17): bloqueo entre restores y copias (sp_getapplock sobre master).
        services.AddScoped<IBloqueoRestauracion, SqlServerBloqueoRestauracion>();

        // Conexión de mantenimiento (H19): ConnectionStrings:Mantenimiento si existe; si no, la de la aplicación.
        services.AddSingleton(new CadenaConexionMantenimiento(CadenaDeConexion.ResolverMantenimiento(configuration)));

        // Regla "esta PC es el servidor" (MT-12): copias y restauración solo se hacen donde corre SQL Server.
        services.AddScoped<IEquipoServidor, Retail.Infrastructure.Persistence.Services.EquipoServidorSqlServer>();

        // Regla "siempre queda un Gerente" (write skew entre terminales): bloqueo de aplicación por base.
        services.AddScoped<IBloqueoGerentes, SqlServerBloqueoGerentes>();

        // Factura única frente a factura suelta (Módulo 5.10): bloqueo por cuenta corriente.
        services.AddScoped<IBloqueoCuentaCorriente, SqlServerBloqueoCuentaCorriente>();
        services.AddScoped<IRestauradorBaseDatos, SqlServerRestauradorBaseDatos>();
        services.AddSingleton(serviceProvider =>
        {
            var opciones = serviceProvider.GetRequiredService<IOptions<BackupOptions>>().Value;
            if (opciones.CantidadMaximaCopias < 1)
            {
                throw new InvalidOperationException(
                    $"{BackupOptions.SectionName}:CantidadMaximaCopias debe ser al menos 1: si no, la retención borraría la copia recién hecha.");
            }

            if (opciones.DiasRetencionPreRestauracion < 1)
            {
                throw new InvalidOperationException(
                    $"{BackupOptions.SectionName}:DiasRetencionPreRestauracion debe ser al menos 1: la copia previa a restaurar es la red de seguridad de los datos reemplazados.");
            }

            return new PoliticaBackup(opciones.CantidadMaximaCopias, ObtenerVersionAplicacion(), opciones.DiasRetencionPreRestauracion);
        });

        // Actualizaciones automáticas (Track 6.8). UrlBase vacía = función deshabilitada: el agente corta antes de usar la
        // fuente, pero igual se registra con una base inofensiva para que la resolución de dependencias no falle.
        AgregarActualizaciones(services, configuration);

        // Copia en la nube: sin token configurado queda apagada. Los plazos los maneja ClienteNube en cada pedido.
        services.Configure<NubeOptions>(configuration.GetSection(NubeOptions.SectionName));
        services.AddHttpClient<ClienteNube>(httpClient => httpClient.Timeout = Timeout.InfiniteTimeSpan);
        services.AddScoped<IBandejaNube, BandejaNube>();
        services.AddScoped<ISubidaNube, SubidaNube>();

        // 6. Procesamiento Streaming de Planillas Excel (MiniExcel)
        services.AddSingleton<IExcelCatalogParser, Retail.Infrastructure.ExternalServices.Excel.ExcelCatalogParser>();

        // 7. Exportación de reportes (RF-26): no tiene estado, así que una única instancia sirve a toda la aplicación.
        services.AddSingleton<IExportadorReportes, Retail.Infrastructure.Reportes.ExportadorReportes>();

        // Exportación del presupuesto a PDF (PS-07): sin estado, igual que el exportador de reportes. Toma el membrete de
        // TicketPrinterSettings, que ya está registrado como opciones.
        services.AddSingleton<IExportadorPresupuestoPdf, Retail.Infrastructure.Presupuestos.ExportadorPresupuestoPdf>();

        // Imagen del pedido para mandarlo al proveedor (Track 4.3, EP-09): sin estado, mismo membrete.
        services.AddSingleton<IGeneradorImagenPedido, Retail.Infrastructure.Pedidos.GeneradorImagenPedido>();

        // Factura en PDF de un comprobante autorizado (VF-16): sin estado; el emisor viaja en el DTO, no en el membrete.
        services.AddSingleton<IExportadorFacturaPdf, Retail.Infrastructure.Facturas.ExportadorFacturaPdf>();

        // Exportación de la lista de artículos a PDF (RF-30): sin estado, mismo membrete.
        services.AddSingleton<IExportadorListaPdf, Retail.Infrastructure.Listas.ExportadorListaPdf>();

        // Exportación del monitor del monotributo a PDF (MM-20): sin estado, mismo membrete.
        services.AddSingleton<IExportadorMonotributoPdf, Retail.Infrastructure.Monotributo.ExportadorMonotributoPdf>();

        // 8. Reemplazamos el doble de prueba por la implementación real de CajaService.
        services.AddScoped<Retail.Application.Interfaces.Services.ICajaService, Retail.Application.Services.CajaService>();
        return services;
    }

    private static void AgregarActualizaciones(IServiceCollection services, IConfiguration configuration)
    {
        var seccion = configuration.GetSection(ActualizacionesSettings.SectionName);
        services.Configure<ActualizacionesSettings>(seccion);

        var opciones = seccion.Get<ActualizacionesSettings>() ?? new ActualizacionesSettings();
        var habilitada = !string.IsNullOrWhiteSpace(opciones.UrlBase);
        var canal = string.IsNullOrWhiteSpace(opciones.Canal) ? "estable" : opciones.Canal.Trim();

        var versionAplicacion = ObtenerVersionAplicacion();
        services.AddSingleton(new PoliticaActualizaciones(canal, habilitada, versionAplicacion));
        services.AddSingleton<IVerificadorFirma>(_ => VerificadorFirmaEcdsa.CrearConClaveEmbebida());

        services.AddHttpClient<IFuenteActualizaciones, FuenteActualizacionesR2>(httpClient =>
        {
            var url = habilitada ? opciones.UrlBase.Trim().TrimEnd('/') + "/" : "http://localhost/";
            if (!Uri.TryCreate(url, UriKind.Absolute, out var baseAddress))
            {
                throw new InvalidOperationException(
                    $"{ActualizacionesSettings.SectionName}:UrlBase no es una dirección válida: '{opciones.UrlBase}'.");
            }

            httpClient.BaseAddress = baseAddress;

            // Los plazos los maneja FuenteActualizacionesR2 (30 s el manifiesto, 30 min el paquete): un único Timeout
            // del cliente no sirve a ambos y, al vencer, no se distingue de una cancelación del operador.
            httpClient.Timeout = Timeout.InfiniteTimeSpan;

            // HttpClient no envía User-Agent por defecto y el Browser Integrity Check / Bot Fight Mode de la zona puede
            // desafiar a clientes anónimos. Además identifica al agente y su versión en la analítica de Cloudflare.
            // Un token de producto no admite espacios ni separadores: se reemplazan por '_' (SemVer normal no los trae).
            httpClient.DefaultRequestHeaders.UserAgent.Add(
                new ProductInfoHeaderValue("Retail-Actualizador", VersionComoTokenDeProducto(versionAplicacion)));
        });

        services.AddSingleton<IInstaladorVersiones, InstaladorVersiones>();
        services.AddSingleton<ITareaActualizacion, TareaActualizacionWindows>();
    }

    /// <summary>
    /// Deja la versión como token válido de User-Agent (RFC 9110): sin espacios ni delimitadores. 1.2.3-beta.1 queda igual.
    /// </summary>
    private static string VersionComoTokenDeProducto(string version)
    {
        var token = new string(version.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '+' ? c : '_').ToArray());
        return token.Length == 0 ? "desconocida" : token;
    }

    /// <summary>
    /// Versión que se registra en cada copia: la del ejecutable que la pide (Retail.App o Retail.Cli comparten la
    /// versión de <c>Directory.Build.props</c>).
    /// </summary>
    private static string ObtenerVersionAplicacion()
    {
        var ensamblado = Assembly.GetEntryAssembly() ?? typeof(DependencyInjection).Assembly;
        var version = ensamblado.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? ensamblado.GetName().Version?.ToString()
            ?? "desconocida";

        // Se descarta el sufijo "+<commit>" que agrega el SDK: alcanza con la versión del producto.
        var corte = version.IndexOf('+', StringComparison.Ordinal);
        return corte > 0 ? version[..corte] : version;
    }
}
