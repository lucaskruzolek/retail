using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Retail.Application;
using Retail.Application.DTOs.Backups;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Infrastructure.Backups;
using Retail.Infrastructure.Persistence.Context;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Backups;

/// <summary>
/// Restauración de punta a punta contra SQL Server Express (RF-22, RF-23, D-17 a D-26): copia real con <c>IBackupService</c>,
/// restore real con <c>IRestauracionService</c> y la inyección de dependencias de producción. Cada operación corre en
/// su propio scope, como lo haría la aplicación, porque tras un restore el contexto viejo apunta a una base reemplazada.
/// </summary>
/// <remarks>
/// Base común, sin pruebas propias, de las tres clases de restauración. Estaban en una sola clase de 19 pruebas, y xUnit
/// ejecuta en serie las pruebas de una misma clase: era la más lenta de la suite. Separadas por escenario, xUnit las
/// corre en paralelo. No se pisan porque cada prueba usa su propia base y su propia carpeta, y el bloqueo de restauración
/// (<c>sp_getapplock</c>) lleva el nombre de la base. Esta clase no declara <c>[Fact]</c>: xUnit ejecutaría una prueba
/// heredada una vez por cada clase derivada.
/// </remarks>
public abstract class RestauracionIntegracionBase : IAsyncLifetime
{
    protected const string NombreGerente = "gerente";
    protected const string ClaveGerente = "Clave2026!";
    protected const string ClaveAdministrador = "ClaveAdmin2026!";

    protected string Vigente { get; } = $"RetailDb_Test_Restauracion_{Guid.NewGuid():N}";
    protected string Directorio { get; } = ServidorDePruebas.CrearCarpetaAccesibleParaElMotor("RetailRestauracionTests");

    // Carpeta común del usuario (como Descargas), SIN permisos para la cuenta del motor: B-3.
    protected string Externa { get; } = Path.Combine(Path.GetTempPath(), $"RetailRestauracionExterna_{Guid.NewGuid():N}");
    protected CompuertaDeCopia Compuerta { get; } = new();
    protected ServiceProvider Servicios { get; private set; } = null!;
    protected int IdGerente { get; private set; }

    /// <summary>
    /// Punto de control de una copia en vuelo: cuando está armada, la copia avisa que empezó y espera la señal para seguir.
    /// </summary>
    protected sealed class CompuertaDeCopia
    {
        private readonly TaskCompletionSource _entro = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _continuar = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Armada { get; set; }

        public Task Entro => _entro.Task;

        public void AvisarQueEntro() => _entro.TrySetResult();

        public Task EsperarSenalAsync() => _continuar.Task;

        public void Liberar() => _continuar.TrySetResult();
    }

    private sealed class EjecutorConCompuerta : IEjecutorBackupBaseDatos
    {
        private readonly IEjecutorBackupBaseDatos _real;
        private readonly CompuertaDeCopia _compuerta;

        public EjecutorConCompuerta(IEjecutorBackupBaseDatos real, CompuertaDeCopia compuerta)
        {
            _real = real;
            _compuerta = compuerta;
        }

        public async Task<ArchivoBackupDto> CrearCopiaAsync(string rutaArchivo, IProgress<int>? progreso, CancellationToken cancellationToken = default)
        {
            if (_compuerta.Armada)
            {
                _compuerta.Armada = false;
                _compuerta.AvisarQueEntro();
                await _compuerta.EsperarSenalAsync();
            }

            return await _real.CrearCopiaAsync(rutaArchivo, progreso, cancellationToken);
        }

        public Task VerificarCopiaAsync(string rutaArchivo, CancellationToken cancellationToken = default)
        {
            return _real.VerificarCopiaAsync(rutaArchivo, cancellationToken);
        }
    }

    protected static string CadenaDe(string baseDeDatos) => ServidorDePruebas.CadenaDeConexion(baseDeDatos);

    protected string CadenaVigente => CadenaDe(Vigente);

    protected static RetailDbContext ContextoDe(string cadena)
    {
        return new RetailDbContext(new DbContextOptionsBuilder<RetailDbContext>().UseSqlServer(cadena).Options);
    }

    public Task InitializeAsync()
    {
        var configuracion = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = CadenaVigente,
                ["ArcaSettings:UseMockArca"] = "true",
                ["BackupSettings:Directorio"] = Directorio,
                ["BackupSettings:CantidadMaximaCopias"] = "14",
                ["BackupSettings:EspacioLibreMinimoMb"] = "1"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplicationServices();
        services.AddAdministracionSistema();
        services.AddInfrastructureServices(configuracion);

        // Mismo ejecutor real, pero una prueba puede detenerlo a mitad de la copia (con la copia viva y su bloqueo tomado).
        services.AddScoped<IEjecutorBackupBaseDatos>(sp =>
            new EjecutorConCompuerta(ActivatorUtilities.CreateInstance<SqlServerEjecutorBackup>(sp), Compuerta));
        Servicios = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await Servicios.DisposeAsync();
        SqlConnection.ClearAllPools();

        // Se limpia aunque la prueba haya fallado a mitad de camino: la vigente, la temporal y todas las anteriores.
        await using (var master = new SqlConnection(CadenaDe("master")))
        {
            await master.OpenAsync();

            var nombres = new List<string> { Vigente, $"{Vigente}_Restaurando" };
            nombres.AddRange(await ListarBasesAnterioresAsync());

            foreach (var nombre in nombres)
            {
                await using var comando = master.CreateCommand();
                var delimitado = $"[{nombre.Replace("]", "]]", StringComparison.Ordinal)}]";
                comando.CommandText =
                    $"IF DB_ID(@nombre) IS NOT NULL BEGIN " +
                    $"BEGIN TRY ALTER DATABASE {delimitado} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; END TRY BEGIN CATCH END CATCH; " +
                    $"DROP DATABASE {delimitado}; END";
                comando.Parameters.AddWithValue("@nombre", nombre);
                await comando.ExecuteNonQueryAsync();
            }
        }

        SqlConnection.ClearAllPools();

        if (Directory.Exists(Directorio))
        {
            Directory.Delete(Directorio, recursive: true);
        }

        if (Directory.Exists(Externa))
        {
            Directory.Delete(Externa, recursive: true);
        }
    }

    // ───────────────────── Ayudas ─────────────────────

    /// <summary>
    /// Ejecuta una operación en un scope nuevo, como una pantalla de la aplicación o una ejecución de la consola.
    /// </summary>
    protected async Task<T> EnScopeAsync<T>(Func<IServiceProvider, Task<T>> operacion)
    {
        await using var scope = Servicios.CreateAsyncScope();
        return await operacion(scope.ServiceProvider);
    }

    protected Task<ResultadoBackupDto> CrearBackupManualAsync()
    {
        return EnScopeAsync(sp => sp.GetRequiredService<IBackupService>().CrearBackupManualAsync(IdGerente, ClaveGerente));
    }

    protected Task<ResultadoRestauracionDto> RestaurarDesdeHistorialAsync(Guid referencia, string password = ClaveGerente)
    {
        return EnScopeAsync(sp => sp.GetRequiredService<IRestauracionService>()
            .RestaurarDesdeHistorialAsync(IdGerente, password, referencia));
    }

    protected Task<ResultadoRestauracionDto> RestaurarDesdeArchivoAsync(string ruta, string password = ClaveGerente)
    {
        return EnScopeAsync(sp => sp.GetRequiredService<IRestauracionService>()
            .RestaurarDesdeArchivoAsync(ruta, NombreGerente, password));
    }

    /// <summary>
    /// Crea la base vigente desde la plantilla ya migrada (como el resto de la suite: migrar en cada test costaba unos
    /// 8 s y hacía de esta clase la más lenta) y da de alta un Gerente con contraseña propia (<c>DebeCambiarPassword</c> en falso) y un
    /// hash BCrypt real, como exige la verificación dentro de la copia (D-18).
    /// </summary>
    protected async Task PrepararBaseConGerenteAsync()
    {
        await using var scope = Servicios.CreateAsyncScope();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

        await using var contexto = ContextoDe(CadenaVigente);
        await contexto.Database.CrearDesdePlantillaAsync();

        var gerente = Usuario.Crear(
            NombreGerente, "Ana", "Perez", hasher.HashPassword("provisoria"), RolUsuarioEnum.Gerente, "ana@example.com");
        gerente.CambiarPasswordPropia(hasher.HashPassword(ClaveGerente));
        contexto.Usuarios.Add(gerente);
        await contexto.SaveChangesAsync();

        IdGerente = gerente.Id;
    }

    protected static async Task AgregarCategoriaAsync(string cadena, string nombre)
    {
        await using var contexto = ContextoDe(cadena);
        var rubro = Rubro.Crear($"Rubro de {nombre}");
        contexto.Rubros.Add(rubro);
        await contexto.SaveChangesAsync();

        contexto.Categorias.Add(Categoria.Crear(nombre, rubro.Id));
        await contexto.SaveChangesAsync();
    }

    protected static async Task<List<string>> CategoriasDeAsync(string baseDeDatos)
    {
        await using var contexto = ContextoDe(CadenaDe(baseDeDatos));
        return await contexto.Categorias.AsNoTracking().Select(c => c.NombreCategoria).ToListAsync();
    }

    protected static async Task<bool> ExisteBaseAsync(string nombre)
    {
        await using var conexion = new SqlConnection(CadenaDe("master"));
        await conexion.OpenAsync();
        await using var comando = conexion.CreateCommand();
        comando.CommandText = "SELECT DB_ID(@nombre);";
        comando.Parameters.AddWithValue("@nombre", nombre);
        var resultado = await comando.ExecuteScalarAsync();
        return resultado is not null and not DBNull;
    }

    /// <summary>
    /// Bases <c>{vigente}_Anterior_*</c>. El guion bajo es comodín de LIKE: se escapa para no mezclar bases ajenas.
    /// </summary>
    protected async Task<List<string>> ListarBasesAnterioresAsync()
    {
        var nombres = new List<string>();
        await using var master = new SqlConnection(CadenaDe("master"));
        await master.OpenAsync();
        await using var comando = master.CreateCommand();
        comando.CommandText = "SELECT name FROM sys.databases WHERE name LIKE @patron ESCAPE '\\';";
        comando.Parameters.AddWithValue("@patron", Vigente.Replace("_", "\\_", StringComparison.Ordinal) + "\\_Anterior\\_%");
        await using var lector = await comando.ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            nombres.Add(lector.GetString(0));
        }

        return nombres;
    }

    protected static void CorromperArchivo(string ruta)
    {
        var bytes = File.ReadAllBytes(ruta);
        for (var i = bytes.Length / 2; i < (bytes.Length / 2) + 64; i++)
        {
            bytes[i] ^= 0xFF;
        }

        File.WriteAllBytes(ruta, bytes);
    }

    protected async Task EliminarVigenteAsync()
    {
        SqlConnection.ClearAllPools();
        await using var master = new SqlConnection(CadenaDe("master"));
        await master.OpenAsync();
        await using var comando = master.CreateCommand();
        comando.CommandText = $"ALTER DATABASE [{Vigente}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{Vigente}];";
        await comando.ExecuteNonQueryAsync();
        SqlConnection.ClearAllPools();
    }

    /// <summary>
    /// Escenario común: datos A, copia manual, y luego datos B en la vigente.
    /// </summary>
    protected async Task<ResultadoBackupDto> PrepararCopiaConDatosAYCambiarABAsync()
    {
        await PrepararBaseConGerenteAsync();
        await AgregarCategoriaAsync(CadenaVigente, "Datos A");
        var copia = await CrearBackupManualAsync();
        await AgregarCategoriaAsync(CadenaVigente, "Datos B");
        return copia;
    }
}
