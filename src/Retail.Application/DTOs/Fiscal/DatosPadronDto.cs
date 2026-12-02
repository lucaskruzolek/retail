using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Fiscal;

/// <summary>
/// Datos de un contribuyente tal como los informa el padrón de ARCA, ya traducidos al vocabulario del dominio (PA-05,
/// PA-06). Son una sugerencia para precargar el formulario del cliente: nunca se guardan solos (PA-10).
/// </summary>
public record class DatosPadronDto
{
    /// <summary>Razón social (persona jurídica) o "APELLIDO, NOMBRE" (persona física); nulo si ARCA no informó ninguno.</summary>
    public string? RazonSocialONombre { get; init; }

    public required CondicionIvaEnum CondicionIva { get; init; }

    /// <summary>Domicilio fiscal con el formato "dirección, localidad, provincia"; nulo si ARCA no informó ninguno.</summary>
    public string? DomicilioFiscal { get; init; }

    /// <summary>La clave fiscal del contribuyente está activa en ARCA.</summary>
    public required bool ClaveActiva { get; init; }
}
