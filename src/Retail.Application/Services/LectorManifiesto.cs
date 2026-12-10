using System.Text.Json;
using FluentValidation;
using Retail.Application.DTOs.Actualizaciones;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;

namespace Retail.Application.Services;

/// <summary>
/// Obtiene el manifiesto de un canal y solo lo entrega si es confiable (AU-4): primero se verifica la firma sobre los
/// bytes exactos, después se deserializa y por último se valida su contenido.
/// </summary>
/// <remarks>
/// El orden importa: deserializar bytes que nadie firmó ya sería procesar datos de un atacante. Las fallas de red
/// (<see cref="HttpRequestException"/>) no se traducen: no son un manifiesto inválido sino un servidor inalcanzable, y
/// quien llama decide si posterga.
/// </remarks>
public sealed class LectorManifiesto
{
    private static readonly JsonSerializerOptions OpcionesJson = new(JsonSerializerDefaults.Web);

    private readonly IFuenteActualizaciones _fuente;
    private readonly IVerificadorFirma _verificador;
    private readonly IValidator<ManifiestoActualizacionDto> _validador;

    public LectorManifiesto(
        IFuenteActualizaciones fuente,
        IVerificadorFirma verificador,
        IValidator<ManifiestoActualizacionDto> validador)
    {
        _fuente = fuente ?? throw new ArgumentNullException(nameof(fuente));
        _verificador = verificador ?? throw new ArgumentNullException(nameof(verificador));
        _validador = validador ?? throw new ArgumentNullException(nameof(validador));
    }

    public async Task<ManifiestoActualizacionDto> LeerAsync(string canal, CancellationToken cancellationToken = default)
    {
        var firmado = await _fuente.ObtenerManifiestoAsync(canal, cancellationToken);

        if (!_verificador.EsValida(firmado.Contenido, firmado.Firma))
        {
            throw new ManifiestoInvalidoException("La firma del manifiesto de actualizaciones no es válida: no se instalará nada.");
        }

        ManifiestoActualizacionDto? manifiesto;
        try
        {
            manifiesto = JsonSerializer.Deserialize<ManifiestoActualizacionDto>(firmado.Contenido, OpcionesJson);
        }
        catch (JsonException ex)
        {
            throw new ManifiestoInvalidoException("El manifiesto de actualizaciones no es un JSON válido.", ex);
        }

        if (manifiesto is null)
        {
            throw new ManifiestoInvalidoException("El manifiesto de actualizaciones está vacío.");
        }

        var resultado = await _validador.ValidateAsync(manifiesto, cancellationToken);
        if (!resultado.IsValid)
        {
            var motivos = string.Join(" ", resultado.Errors.Select(e => e.ErrorMessage));
            throw new ManifiestoInvalidoException($"El manifiesto de actualizaciones no es válido. {motivos}");
        }

        return manifiesto;
    }
}
