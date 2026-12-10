namespace Retail.Application.DTOs.Actualizaciones;

/// <summary>
/// Parámetros de las actualizaciones. Los arma la Infraestructura a partir de la sección <c>Actualizaciones</c> de
/// <c>appsettings.json</c>, como <c>PoliticaBackup</c>: Application no depende del sistema de configuración.
/// </summary>
/// <param name="Canal">Canal que sigue esta PC (<c>piloto</c> o <c>estable</c>).</param>
/// <param name="Habilitada">Falso cuando no hay URL configurada: la función queda deshabilitada.</param>
/// <param name="VersionAplicacion">Versión del proceso en ejecución; se usa cuando la PC no tiene el formato de carpetas
/// por versión (por ejemplo, en desarrollo).</param>
public sealed record PoliticaActualizaciones(string Canal, bool Habilitada, string VersionAplicacion);
