using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Retail.Infrastructure.Nube;

/// <summary>
/// Una tabla que se copia a la nube, con las columnas que se envían. Sale del modelo de EF Core menos lo que no debe subir:
/// la estructura de la copia vive en <c>supabase/migrations</c> y una prueba verifica que ambas coincidan.
/// </summary>
internal sealed record TablaDeLaCopia(string Nombre, string Clave, IReadOnlyList<string> Columnas)
{
    // Registros técnicos de esta instalación.
    private static readonly HashSet<string> TablasExcluidas = new(StringComparer.OrdinalIgnoreCase)
    {
        "REGISTROS_BACKUP", "REGISTROS_RESTAURACION", "REGISTROS_ACTUALIZACION"
    };

    // Credenciales y datos de acceso de los usuarios, y el identificador que solo sirve para no importar dos veces.
    private static readonly HashSet<string> ColumnasExcluidas = new(StringComparer.OrdinalIgnoreCase)
    {
        "USUARIOS.password_hash", "USUARIOS.debe_cambiar_password", "USUARIOS.intentos_autorizacion_fallidos",
        "USUARIOS.email_recuperacion", "PRESUPUESTOS.id_origen_nube", "LISTAS_ARTICULOS.id_origen_nube"
    };

    /// <summary>Nombre en la copia: PostgreSQL usa minúsculas.</summary>
    public string NombreEnLaNube => Nombre.ToLowerInvariant();

    public string ClaveEnLaNube => Clave.ToLowerInvariant();

    public static IReadOnlyList<TablaDeLaCopia> Obtener(IModel modelo)
    {
        return modelo.GetRelationalModel().Tables
            .Where(t => !TablasExcluidas.Contains(t.Name))
            .OrderBy(t => t.Name, StringComparer.Ordinal)
            .Select(t => new TablaDeLaCopia(
                t.Name,
                t.PrimaryKey!.Columns.Single().Name,
                t.Columns
                    .Where(c => c.StoreType != "rowversion" && !ColumnasExcluidas.Contains($"{t.Name}.{c.Name}"))
                    .Select(c => c.Name)
                    .ToList()))
            .ToList();
    }

    /// <summary>
    /// Página de filas en orden de clave: la clave y la fila entera como JSON, armado por SQL Server. Las fechas UTC viajan
    /// sin zona y PostgreSQL las toma como UTC, la zona de la sesión de la API.
    /// </summary>
    public string ConsultaDePagina(int filas)
    {
        var columnas = string.Join(", ", Columnas.Select(c => $"t.{Delimitar(c)} AS {Delimitar(c.ToLowerInvariant())}"));
        var clave = $"t.{Delimitar(Clave)}";
        return $"SELECT TOP ({filas}) {clave}, (SELECT {columnas} FOR JSON PATH, INCLUDE_NULL_VALUES, WITHOUT_ARRAY_WRAPPER) "
            + $"FROM {Delimitar(Nombre)} AS t WHERE {clave} > @desde ORDER BY {clave};";
    }

    private static string Delimitar(string identificador)
    {
        return $"[{identificador.Replace("]", "]]", StringComparison.Ordinal)}]";
    }
}
