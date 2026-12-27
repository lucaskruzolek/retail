using Retail.Domain.Common;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;

namespace Retail.Domain.Entities;

/// <summary>
/// Raíz de Agregado que registra la aprobación y el resultado de una actualización del producto (AU-10):
/// <c>Aprobada → Aplicada | Fallida | Cancelada</c>.
/// </summary>
/// <remarks>
/// Es también el canal por el que la aplicación (que no puede escribir en Program Files) le pide a la tarea
/// privilegiada que actúe. Quien aprobó se guarda como una foto (<see cref="IdUsuarioAprobo"/> +
/// <see cref="NombreUsuarioAprobo"/>) y no como clave foránea, igual que en <see cref="RegistroBackup"/>: un registro de
/// auditoría debe conservar quién fue aunque la cuenta cambie o la base se restaure desde una copia anterior.
/// </remarks>
public class RegistroActualizacion : BaseEntity, IAggregateRoot
{
    public const int LongitudMaximaVersion = 50;
    public const int LongitudMaximaNombreUsuario = 100;
    public const int LongitudMaximaDetalle = 1000;

    /// <summary>
    /// Nombre con el que se registra una aprobación automática (canal piloto), que no la hizo ninguna persona.
    /// </summary>
    public const string NombreSistema = "Sistema (canal piloto)";

    // Lo usa EF Core para materializar la entidad desde la base; el código de negocio usa Aprobar.
    private RegistroActualizacion()
    {
    }

    /// <summary>
    /// Versión a instalar, en su forma canónica.
    /// </summary>
    public string Version { get; private set; } = string.Empty;

    public EstadoActualizacionEnum Estado { get; private set; }

    /// <summary>
    /// Momento (UTC) a partir del cual la tarea puede aplicarla: "esta noche" o "ahora".
    /// </summary>
    public DateTime FechaProgramadaUtc { get; private set; }

    /// <summary>
    /// Gerente que la aprobó; <c>null</c> en una aprobación automática.
    /// </summary>
    public int? IdUsuarioAprobo { get; private set; }

    public string NombreUsuarioAprobo { get; private set; } = string.Empty;

    public DateTime FechaAprobacionUtc { get; private set; }

    public DateTime? FechaFinUtc { get; private set; }

    /// <summary>
    /// Versión que estaba activa antes de aplicar esta.
    /// </summary>
    public string? VersionAnterior { get; private set; }

    public string? Detalle { get; private set; }

    private const string PrefijoMotivoProgramada = "Actualización a la versión ";
    private const string PrefijoMotivoEnCurso = "Aplicando la actualización a la versión ";
    private const string SeparadorProgreso = " · ";

    /// <summary>
    /// La aprobó un Gerente, así que puede cerrar las sesiones abiertas (AU-20). La automática del canal piloto no.
    /// </summary>
    public bool AprobadaPorUnaPersona => IdUsuarioAprobo is not null;

    /// <summary>
    /// Texto del aviso de mantenimiento (MT-12) de esta versión. Lo usa la UI al programarlo y la tarea al levantarlo:
    /// comparar el motivo es lo que evita cancelar el mantenimiento de otra causa (por ejemplo, una restauración).
    /// </summary>
    public static string MotivoMantenimientoPara(VersionProducto version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return $"{PrefijoMotivoProgramada}{version}";
    }

    /// <summary>
    /// Motivo de una actualización que se aplica ya: las terminales se cierran al verlo y nadie puede iniciar sesión. Lo pone
    /// "Actualizar ahora" sin <paramref name="progreso"/>; el servidor lo agrega cuando empieza a trabajar.
    /// </summary>
    public static string MotivoEnCursoPara(VersionProducto version, string? progreso = null)
    {
        ArgumentNullException.ThrowIfNull(version);
        return progreso is null
            ? $"{PrefijoMotivoEnCurso}{version}"
            : $"{PrefijoMotivoEnCurso}{version}{SeparadorProgreso}{progreso}";
    }

    /// <summary>El aviso es de la actualización a esta versión, en cualquiera de sus pasos.</summary>
    public static bool EsMotivoDe(VersionProducto version, string? motivo)
    {
        return motivo is not null
            && (motivo == MotivoMantenimientoPara(version)
                || motivo == MotivoEnCursoPara(version)
                || motivo.StartsWith(MotivoEnCursoPara(version, string.Empty), StringComparison.Ordinal));
    }

    /// <summary>El avance que informó el servidor, o <c>null</c> si todavía no empezó a aplicarla.</summary>
    public static string? ObtenerProgreso(string? motivo)
    {
        if (motivo is null || !EsMotivoEnCurso(motivo))
        {
            return null;
        }

        var corte = motivo.IndexOf(SeparadorProgreso, StringComparison.Ordinal);
        return corte < 0 ? null : motivo[(corte + SeparadorProgreso.Length)..];
    }

    /// <summary>El aviso de mantenimiento es de una actualización, programada o en curso (y no de una restauración).</summary>
    public static bool EsMotivoDeActualizacion(string? motivo) =>
        motivo is not null
        && (motivo.StartsWith(PrefijoMotivoProgramada, StringComparison.Ordinal) || EsMotivoEnCurso(motivo));

    public static bool EsMotivoEnCurso(string? motivo) =>
        motivo is not null && motivo.StartsWith(PrefijoMotivoEnCurso, StringComparison.Ordinal);

    /// <summary>
    /// Aprobación de un Gerente. Una fecha anterior a un minuto atrás es un error de carga: "ahora" se admite porque
    /// la pantalla y el servidor no tienen exactamente la misma hora.
    /// </summary>
    public static RegistroActualizacion Aprobar(
        VersionProducto version,
        DateTime fechaProgramadaUtc,
        int idUsuario,
        string nombreUsuario,
        DateTime ahoraUtc)
    {
        ArgumentNullException.ThrowIfNull(version);

        if (idUsuario <= 0)
        {
            throw new DomainException("Una actualización aprobada por una persona debe registrar quién la aprobó.");
        }

        if (fechaProgramadaUtc < ahoraUtc.AddMinutes(-1))
        {
            throw new DomainException("La fecha programada de la actualización no puede estar en el pasado.");
        }

        return Crear(version, fechaProgramadaUtc, idUsuario, nombreUsuario, ahoraUtc);
    }

    /// <summary>
    /// Aprobación del canal piloto (AU-9): sin usuario y lista para aplicarse de inmediato.
    /// </summary>
    public static RegistroActualizacion AprobarAutomaticamente(VersionProducto version, DateTime ahoraUtc)
    {
        ArgumentNullException.ThrowIfNull(version);
        return Crear(version, ahoraUtc, null, NombreSistema, ahoraUtc);
    }

    public VersionProducto ObtenerVersion() => VersionProducto.Parse(Version);

    /// <summary>
    /// Está aprobada y ya llegó la hora programada.
    /// </summary>
    public bool EstaListaParaAplicar(DateTime ahoraUtc) =>
        Estado == EstadoActualizacionEnum.Aprobada && ahoraUtc >= FechaProgramadaUtc;

    public void RegistrarAplicada(VersionProducto? versionAnterior, DateTime ahoraUtc)
    {
        ExigirAprobada("registrar como aplicada");

        VersionAnterior = versionAnterior?.ToString();
        Estado = EstadoActualizacionEnum.Aplicada;
        FechaFinUtc = ahoraUtc;
    }

    /// <summary>
    /// La actualización no pudo aplicarse. Se conserva el motivo para el diagnóstico y no se reintenta sola.
    /// </summary>
    public void RegistrarFallo(string detalle, DateTime ahoraUtc)
    {
        ExigirAprobada("registrar el fallo de");

        var mensaje = string.IsNullOrWhiteSpace(detalle) ? "Error sin detalle." : detalle.Trim();
        Detalle = mensaje.Length > LongitudMaximaDetalle ? mensaje[..LongitudMaximaDetalle] : mensaje;
        Estado = EstadoActualizacionEnum.Fallida;
        FechaFinUtc = ahoraUtc;
    }

    public void Cancelar(DateTime ahoraUtc)
    {
        ExigirAprobada("cancelar");

        Estado = EstadoActualizacionEnum.Cancelada;
        FechaFinUtc = ahoraUtc;
    }

    private static RegistroActualizacion Crear(
        VersionProducto version,
        DateTime fechaProgramadaUtc,
        int? idUsuario,
        string nombreUsuario,
        DateTime ahoraUtc)
    {
        var nombre = nombreUsuario?.Trim() ?? string.Empty;
        if (nombre.Length == 0)
        {
            throw new DomainException("Debe indicarse el nombre de quien aprobó la actualización.");
        }

        if (nombre.Length > LongitudMaximaNombreUsuario)
        {
            throw new DomainException($"El nombre de quien aprobó supera los {LongitudMaximaNombreUsuario} caracteres.");
        }

        var texto = version.ToString();
        if (texto.Length > LongitudMaximaVersion)
        {
            throw new DomainException($"La versión supera los {LongitudMaximaVersion} caracteres.");
        }

        return new RegistroActualizacion
        {
            Version = texto,
            Estado = EstadoActualizacionEnum.Aprobada,
            FechaProgramadaUtc = fechaProgramadaUtc,
            IdUsuarioAprobo = idUsuario,
            NombreUsuarioAprobo = nombre,
            FechaAprobacionUtc = ahoraUtc
        };
    }

    private void ExigirAprobada(string operacion)
    {
        if (Estado != EstadoActualizacionEnum.Aprobada)
        {
            throw new TransicionActualizacionInvalidaException(Estado, operacion);
        }
    }
}
