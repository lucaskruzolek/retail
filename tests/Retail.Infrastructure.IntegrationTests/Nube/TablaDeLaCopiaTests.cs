using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Retail.Infrastructure.Nube;
using Retail.Infrastructure.Persistence.Context;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Nube;

/// <summary>
/// La copia en la nube debe tener exactamente las tablas y columnas que Retail sube. Si esta prueba falla después de una
/// migración de EF Core, falta agregar la migración equivalente en <c>supabase/migrations</c> (y aplicarla en Supabase antes
/// de publicar la versión), o excluir el dato en <see cref="TablaDeLaCopia"/> si no debe salir de la base local.
/// </summary>
public partial class TablaDeLaCopiaTests
{
    [Fact]
    public void Obtener_ModeloActual_CoincideConElEsquemaDeSupabase()
    {
        TablasDeRetail().ToDictionary(t => t.NombreEnLaNube, t => t.Columnas.Select(c => c.ToLowerInvariant()).Order().ToList())
            .Should().BeEquivalentTo(TablasDeSupabase());
    }

    [Fact]
    public void Obtener_Usuarios_NoIncluyeCredenciales()
    {
        TablasDeRetail().Single(t => t.Nombre == "USUARIOS").Columnas
            .Should().BeEquivalentTo("id_usuario", "apellido", "nombre", "nombre_usuario", "id_rol", "created_at", "deleted_at");
    }

    private static IReadOnlyList<TablaDeLaCopia> TablasDeRetail()
    {
        using var contexto = new RetailDbContext(new DbContextOptionsBuilder<RetailDbContext>().UseSqlServer("Server=.").Options);
        return TablaDeLaCopia.Obtener(contexto.Model);
    }

    private static Dictionary<string, List<string>> TablasDeSupabase()
    {
        var sql = string.Join('\n', Directory.GetFiles(CarpetaDeMigraciones(), "*.sql").Order().Select(File.ReadAllText));
        var tablas = CrearTabla().Matches(sql)
            .Where(m => !EsPropiaDeLaNube(m.Groups[1].Value))
            .ToDictionary(m => m.Groups[1].Value, m => Columna().Matches(m.Groups[2].Value).Select(c => c.Groups[1].Value).ToList());

        foreach (var agregada in AgregarColumna().Matches(sql).Where(m => !EsPropiaDeLaNube(m.Groups[1].Value)))
        {
            // Las columnas generadas (la búsqueda) las calcula la nube: no se suben.
            if (!agregada.Groups[3].Value.Contains("generated", StringComparison.OrdinalIgnoreCase))
            {
                tablas[agregada.Groups[1].Value].Add(agregada.Groups[2].Value);
            }
        }

        return tablas.ToDictionary(t => t.Key, t => t.Value.Order().ToList());
    }

    /// <summary>Tablas que existen solo en la nube: Retail no las sube.</summary>
    private static bool EsPropiaDeLaNube(string tabla)
    {
        return tabla.EndsWith("_pendientes", StringComparison.Ordinal) || tabla == "sincronizaciones";
    }

    private static string CarpetaDeMigraciones()
    {
        for (var carpeta = new DirectoryInfo(AppContext.BaseDirectory); carpeta is not null; carpeta = carpeta.Parent)
        {
            var candidata = Path.Combine(carpeta.FullName, "supabase", "migrations");
            if (Directory.Exists(candidata))
            {
                return candidata;
            }
        }

        throw new DirectoryNotFoundException("No se encontró supabase/migrations subiendo desde " + AppContext.BaseDirectory);
    }

    [GeneratedRegex(@"create table public\.(\w+) \((.*?)\n\);", RegexOptions.Singleline)]
    private static partial Regex CrearTabla();

    [GeneratedRegex(@"(?:^|,)\s*([a-z_]+) (?:integer|varchar|char|numeric|boolean|timestamptz|timestamp|date)\b")]
    private static partial Regex Columna();

    [GeneratedRegex(@"alter table public\.(\w+)\s+add column (\w+)([^;]*);", RegexOptions.IgnoreCase)]
    private static partial Regex AgregarColumna();
}
