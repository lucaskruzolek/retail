using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Retail.Domain.Entities;
using Retail.Infrastructure.Persistence.Context;
using Retail.Infrastructure.Persistence.Initialization;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests;

/// <summary>
/// Escala del monotributo (Módulo 5.7) contra SQL Server Express: ida y vuelta de la raíz con sus once categorías, el
/// índice único filtrado de la fecha de vigencia, el CHECK de la letra, el semillero idempotente y el esquema sin los
/// parámetros físicos (MM-26).
/// </summary>
public class EscalaMonotributoPersistenciaTests : IAsyncLifetime, IDisposable
{
    private static readonly DateOnly Vigencia = new(2026, 2, 1);

    // CA1861: arreglos constantes como campos, no como argumentos.
    private static readonly string[] ColumnasVigentes = ["tope_ingresos", "categoria_monotributo"];

    private static readonly string[] ColumnasQuitadas = ["superficie_m2", "energia_kwh", "alquileres", "alquileres_anuales"];

    private readonly string _dbName = $"RetailDb_Test_EscalaMono_{Guid.NewGuid():N}";
    private RetailDbContext _context = null!;

    public async Task InitializeAsync()
    {
        _context = CrearContexto();
        await _context.Database.CrearDesdePlantillaAsync();
    }

    public async Task DisposeAsync()
    {
        await _context.Database.EnsureDeletedAsync();
        await _context.DisposeAsync();
    }

    public void Dispose()
    {
        _context?.Dispose();
        GC.SuppressFinalize(this);
    }

    private RetailDbContext CrearContexto()
    {
        var options = new DbContextOptionsBuilder<RetailDbContext>()
            .UseSqlServer(ServidorDePruebas.CadenaDeConexion(_dbName))
            .Options;

        return new RetailDbContext(options);
    }

    private static EscalaMonotributo CrearEscala(DateOnly vigenteDesde)
    {
        return EscalaMonotributo.Crear(vigenteDesde, "Fuente de prueba", 700_000m, 80m, SemilleroEscalaMonotributo.Categorias);
    }

    [Fact]
    public async Task GuardarEscala_ConSusOnceCategorias_LaPersisteYOtroContextoLaLee()
    {
        _context.EscalasMonotributo.Add(CrearEscala(Vigencia));
        await _context.SaveChangesAsync();

        await using var otroContexto = CrearContexto();
        var leida = await otroContexto.EscalasMonotributo
            .AsNoTracking()
            .Include(e => e.Categorias)
            .SingleAsync(e => e.VigenteDesde == Vigencia);

        leida.Fuente.Should().Be("Fuente de prueba");
        leida.PrecioUnitarioMaximo.Should().Be(700_000m);
        leida.PorcentajeComprasExclusion.Should().Be(80m);
        leida.Categorias.Select(c => c.Letra).Should().Equal("ABCDEFGHIJK".ToCharArray());
        leida.CategoriaMaxima.TopeIngresosAnuales.Should().Be(126_610_838.75m);
        leida.ObtenerCategoria('C').TopeIngresosAnuales.Should().Be(24_670_494.31m);
    }

    [Fact]
    public async Task GuardarEscala_ConLaMismaVigenciaQueOtraActiva_LaBaseLoRechaza()
    {
        _context.EscalasMonotributo.Add(CrearEscala(Vigencia));
        await _context.SaveChangesAsync();

        _context.EscalasMonotributo.Add(CrearEscala(Vigencia));
        var accion = async () => await _context.SaveChangesAsync();

        var excepcion = await accion.Should().ThrowAsync<DbUpdateException>();
        excepcion.WithInnerException<SqlException>().Which.Number.Should().Be(2601);
    }

    [Fact]
    public async Task GuardarEscala_ConLaVigenciaDeUnaEscalaDadaDeBaja_LoPermite()
    {
        var anterior = CrearEscala(Vigencia);
        _context.EscalasMonotributo.Add(anterior);
        await _context.SaveChangesAsync();
        anterior.MarkAsDeleted();
        await _context.SaveChangesAsync();

        _context.EscalasMonotributo.Add(CrearEscala(Vigencia));
        var accion = async () => await _context.SaveChangesAsync();

        await accion.Should().NotThrowAsync();
    }

    [Fact]
    public async Task GuardarEscala_ConUnaLetraFueraDeAaK_ElCheckLaRechaza()
    {
        var escala = CrearEscala(Vigencia);
        _context.EscalasMonotributo.Add(escala);
        await _context.SaveChangesAsync();

        var accion = async () => await _context.Database.ExecuteSqlRawAsync(
            "UPDATE CATEGORIAS_MONOTRIBUTO SET letra = 'Z' WHERE letra = 'A'");

        var excepcion = await accion.Should().ThrowAsync<SqlException>();
        excepcion.Which.Number.Should().Be(547);
    }

    [Fact]
    public async Task ActualizarValores_SobreUnaEscalaPersistida_ConservaLasCategoriasYGuardaLosCambios()
    {
        _context.EscalasMonotributo.Add(CrearEscala(Vigencia));
        await _context.SaveChangesAsync();

        var escala = await _context.EscalasMonotributo.Include(e => e.Categorias).SingleAsync();
        var nuevos = SemilleroEscalaMonotributo.Categorias
            .Select(c => c with { TopeIngresos = c.TopeIngresos + 1m })
            .ToList();
        escala.ActualizarValores("Corregida", 800_000m, null, nuevos);
        await _context.SaveChangesAsync();

        await using var otroContexto = CrearContexto();
        var leida = await otroContexto.EscalasMonotributo.Include(e => e.Categorias).SingleAsync();
        leida.Fuente.Should().Be("Corregida");
        leida.PorcentajeComprasExclusion.Should().BeNull();
        leida.Categorias.Should().HaveCount(11);
        leida.ObtenerCategoria('A').TopeIngresosAnuales.Should().Be(12_009_411.45m);
    }

    [Fact]
    public async Task SembrarAsync_SobreUnaBaseSinEscala_CreaLaEscalaDeAgosto2026ConSusOnceCategorias()
    {
        var creada = await SemilleroEscalaMonotributo.SembrarAsync(_context);

        creada.Should().BeTrue();
        var escala = await _context.EscalasMonotributo.AsNoTracking().Include(e => e.Categorias).SingleAsync();
        escala.VigenteDesde.Should().Be(new DateOnly(2026, 8, 1));
        escala.Fuente.Should().Be(SemilleroEscalaMonotributo.Fuente);
        escala.PrecioUnitarioMaximo.Should().Be(716_840.77m);
        escala.PorcentajeComprasExclusion.Should().Be(80m);
        escala.Categorias.Should().HaveCount(11);
    }

    [Fact]
    public async Task SembrarAsync_EjecutadoDosVeces_DejaUnaSolaEscala()
    {
        await SemilleroEscalaMonotributo.SembrarAsync(_context);

        var segunda = await SemilleroEscalaMonotributo.SembrarAsync(_context);

        segunda.Should().BeFalse();
        (await _context.EscalasMonotributo.CountAsync()).Should().Be(1);
        (await _context.CategoriasMonotributo.CountAsync()).Should().Be(11);
    }

    [Fact]
    public async Task SembrarAsync_ConLaEscalaDadaDeBaja_NoLaVuelveACrear()
    {
        await SemilleroEscalaMonotributo.SembrarAsync(_context);
        var escala = await _context.EscalasMonotributo.SingleAsync();
        escala.MarkAsDeleted();
        await _context.SaveChangesAsync();

        var creada = await SemilleroEscalaMonotributo.SembrarAsync(_context);

        creada.Should().BeFalse();
        (await _context.EscalasMonotributo.IgnoreQueryFilters().CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task ConfiguracionComercial_ConPerfilDeMonotributo_LoPersisteEnLaFilaUnica()
    {
        var configuracion = await _context.ConfiguracionesComerciales.SingleAsync();
        configuracion.CambiarPerfilMonotributo('E');
        await _context.SaveChangesAsync();

        await using var otroContexto = CrearContexto();
        var leida = await otroContexto.ConfiguracionesComerciales.AsNoTracking().SingleAsync();
        leida.CategoriaMonotributoDeclarada.Should().Be('E');
    }

    [Fact]
    public async Task Esquema_TrasLaMigracionQuitarParametrosFisicos_NoTieneSuperficieEnergiaNiAlquileres()
    {
        // MM-26: la migración QuitarParametrosFisicosMonotributo borra las seis columnas de las dos tablas.
        var columnas = await _context.Database
            .SqlQuery<string>($"""
                SELECT COLUMN_NAME AS Value
                FROM INFORMATION_SCHEMA.COLUMNS
                WHERE TABLE_NAME IN ('CATEGORIAS_MONOTRIBUTO', 'CONFIGURACION_COMERCIAL')
                """)
            .ToListAsync();

        columnas.Should().Contain(ColumnasVigentes);
        columnas.Should().NotContain(ColumnasQuitadas);
    }

    [Fact]
    public async Task ConfiguracionComercial_ConUnaLetraFueraDeAaK_ElCheckLaRechaza()
    {
        var accion = async () => await _context.Database.ExecuteSqlRawAsync(
            "UPDATE CONFIGURACION_COMERCIAL SET categoria_monotributo = 'Z'");

        var excepcion = await accion.Should().ThrowAsync<SqlException>();
        excepcion.Which.Number.Should().Be(547);
    }
}
