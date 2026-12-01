namespace Retail.Infrastructure.ExternalServices.ArcaSdk;

/// <summary>
/// Opciones de la integración con el sidecar fiscal (FE-25). Son configuración de cada equipo y no viajan en el
/// contrato del cliente: el CUIT del comercio vive en la base (FE-03) y el punto de venta es de cada terminal (FE-10).
/// </summary>
public class ArcaOptions
{
    public const string SectionName = "ArcaSettings";

    /// <summary>Dirección del sidecar, que solo escucha en loopback.</summary>
    public string BaseUrl { get; set; } = "http://127.0.0.1:8085";

    /// <summary>Timeout del <see cref="HttpClient"/> para las consultas (último autorizado, consulta, salud).</summary>
    public int TimeoutSeconds { get; set; } = 10;

    /// <summary>
    /// Tiempo máximo que espera el servicio de aplicación una emisión antes de dejarla incierta. Es mayor que
    /// <see cref="TimeoutSeconds"/> porque ARCA puede demorar más al autorizar.
    /// </summary>
    public int PresupuestoEmisionSegundos { get; set; } = 12;

    /// <summary>Usa el emulador en memoria de ARCA (<see cref="MockArcaClient"/>) en lugar del sidecar.</summary>
    public bool UseMockArca { get; set; } = true;

    /// <summary>Verdadero para el entorno de producción de ARCA; falso para homologación.</summary>
    public bool Produccion { get; set; }

    /// <summary>Ruta del certificado digital (.crt) del comercio.</summary>
    public string RutaCertificado { get; set; } = string.Empty;

    /// <summary>Ruta de la clave privada (.key) del comercio.</summary>
    public string RutaClavePrivada { get; set; } = string.Empty;

    /// <summary>Ruta del ejecutable de Node.js con el que se lanza el sidecar (F6).</summary>
    public string RutaNode { get; set; } = @"sidecar\node.exe";

    /// <summary>Ruta del sidecar compilado (F6). Las rutas relativas se resuelven contra la carpeta de la aplicación.</summary>
    public string RutaSidecar { get; set; } = @"sidecar\sidecar.bundle.js";

    /// <summary>Segundos que espera la aplicación a que el sidecar que acaba de lanzar responda en <c>/health</c>.</summary>
    public int EsperaArranqueSegundos { get; set; } = 20;

    /// <summary>Cada cuántos segundos se consulta <c>/health</c> una vez arrancado el sidecar (FE-38).</summary>
    public int IntervaloSupervisionSegundos { get; set; } = 15;
}
