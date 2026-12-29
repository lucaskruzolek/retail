using Retail.Application.DTOs.Common;
using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Clientes;

/// <summary>
/// Información completa de un cliente del comercio y su estado de cuenta corriente.
/// </summary>
public record class ClienteDto : BaseDto
{
    public required int IdCliente { get; init; }
    public required string RazonSocialONombre { get; init; }

    /// <summary>Tipo de documento; <c>null</c> si el cliente no tiene documento.</summary>
    public TipoDocumentoEnum? TipoDocumento { get; init; }

    /// <summary>Número de documento; <c>null</c> si el cliente no tiene documento.</summary>
    public string? NumeroDocumento { get; init; }
    public required CondicionIvaEnum CondicionIva { get; init; }
    public string? DomicilioFiscal { get; init; }
    public string? Telefono { get; init; }
    public string? Email { get; init; }
    public required bool TieneCuentaCorriente { get; init; }
    public required decimal LimiteCredito { get; init; }
    public bool SinLimiteCredito { get; init; }
    public required decimal SaldoCuentaCorriente { get; init; }
    public decimal CreditoDisponible => !TieneCuentaCorriente ? 0m
        : SinLimiteCredito ? decimal.MaxValue
        : Math.Max(0m, LimiteCredito - SaldoCuentaCorriente);
    public bool TieneDeuda => SaldoCuentaCorriente > 0m;

    /// <summary>"DNI: 12345678", o "Sin documento" si el cliente se cargó sin él.</summary>
    public string TextoDocumento => TipoDocumento is null || NumeroDocumento is null
        ? "Sin documento"
        : $"{TipoDocumento}: {NumeroDocumento}";
}
