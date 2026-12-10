using FluentValidation;
using Retail.Application.DTOs.Actualizaciones;
using Retail.Domain.ValueObjects;

namespace Retail.Application.Validators;

/// <summary>
/// Validador de frontera del manifiesto. La firma garantiza quién lo escribió, no que su contenido sea sano: la ruta del
/// paquete, por ejemplo, se usa para armar una URL y no debe poder escapar de la raíz del bucket.
/// </summary>
public class ManifiestoActualizacionValidator : AbstractValidator<ManifiestoActualizacionDto>
{
    public const long TamanoMaximoBytes = 1024L * 1024 * 1024;
    public const int LongitudMaximaMigracion = 150;

    public ManifiestoActualizacionValidator()
    {
        RuleFor(x => x.Version)
            .Must(version => VersionProducto.TryParse(version, out _))
            .WithMessage("La versión del manifiesto no es válida.");

        RuleFor(x => x.Paquete)
            .Must(EsRutaRelativaDeZip)
            .WithMessage("El paquete del manifiesto debe ser una ruta relativa que termine en .zip, sin '..'.");

        RuleFor(x => x.Sha256)
            .Matches("^[0-9a-f]{64}$")
            .WithMessage("El SHA-256 del manifiesto debe tener 64 caracteres hexadecimales en minúsculas.");

        RuleFor(x => x.TamanoBytes)
            .InclusiveBetween(1, TamanoMaximoBytes)
            .WithMessage("El tamaño del paquete debe estar entre 1 byte y 1 GiB.");

        RuleFor(x => x.UltimaMigracion)
            .MaximumLength(LongitudMaximaMigracion)
            .WithMessage($"La última migración no puede superar los {LongitudMaximaMigracion} caracteres.");
    }

    private static bool EsRutaRelativaDeZip(string? paquete)
    {
        if (string.IsNullOrWhiteSpace(paquete))
        {
            return false;
        }

        return paquete[0] is not ('/' or '\\')
            && !paquete.Contains("..", StringComparison.Ordinal)
            && paquete.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
    }
}
