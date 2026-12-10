using System.Globalization;
using Retail.App.Services;
using Retail.Application.DTOs.Actualizaciones;
using Retail.Domain.Enums;

namespace Retail.App.ViewModels.Ajustes;

/// <summary>
/// Fila del historial de actualizaciones: el registro del servidor con las fechas ya convertidas a la hora local de esta PC.
/// </summary>
public sealed class RegistroActualizacionFilaViewModel
{
    private const string FormatoFecha = "dd/MM/yyyy HH:mm";
    private const string SinDato = "—";

    private static readonly CultureInfo CulturaArgentina = new("es-AR");

    public RegistroActualizacionFilaViewModel(RegistroActualizacionDto registro)
    {
        ArgumentNullException.ThrowIfNull(registro);

        IdRegistro = registro.IdRegistroActualizacion;
        Version = registro.Version;
        Estado = registro.Estado;
        Programada = Formatear(registro.FechaProgramadaUtc);
        AprobadaPor = registro.NombreUsuarioAprobo;
        Finalizada = registro.FechaFinUtc is { } fin ? Formatear(fin) : SinDato;
        VersionAnterior = string.IsNullOrWhiteSpace(registro.VersionAnterior) ? SinDato : registro.VersionAnterior;
        Detalle = registro.Detalle;
    }

    public int IdRegistro { get; }

    public string Version { get; }

    public EstadoActualizacionEnum Estado { get; }

    public string EstadoTexto => Estado.ToString();

    /// <summary>Hora local en que la tarea del servidor aplicará (o aplicó) la versión.</summary>
    public string Programada { get; }

    public string AprobadaPor { get; }

    public string Finalizada { get; }

    public string VersionAnterior { get; }

    /// <summary>" (desde 1.2.1)" o vacío cuando el registro no tiene versión anterior (todavía no se aplicó).</summary>
    public string DesdeTexto => VersionAnterior == SinDato ? string.Empty : $" (desde {VersionAnterior})";

    public string? Detalle { get; }

    public bool TieneDetalle => !string.IsNullOrWhiteSpace(Detalle);

    private static string Formatear(DateTime utc)
    {
        return ConversionHora.AHoraLocal(utc).ToString(FormatoFecha, CulturaArgentina);
    }
}
