namespace Retail.Application.DTOs.Actualizaciones;

/// <summary>
/// Lo que muestra Ajustes sobre las actualizaciones: la versión de esta PC y la que ofrece el canal.
/// </summary>
/// <param name="RequiereMigrar">La versión disponible trae migraciones que la base todavía no tiene.</param>
/// <param name="HayVersionNueva">La versión disponible es mayor que la instalada (AU-5).</param>
public sealed record ActualizacionDisponibleDto(
    string VersionInstalada,
    string VersionDisponible,
    DateTimeOffset Publicado,
    string? Notas,
    bool RequiereMigrar,
    bool HayVersionNueva);
