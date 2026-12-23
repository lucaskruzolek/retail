using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Services;

/// <summary>
/// Pruebas que miden la memoria del proceso: corren solas, porque lo que reservan otras pruebas en paralelo entraría en la
/// medición.
/// </summary>
[CollectionDefinition(Nombre, DisableParallelization = true)]
public sealed class MedicionDeMemoriaColeccion
{
    public const string Nombre = "MedicionDeMemoria";
}
