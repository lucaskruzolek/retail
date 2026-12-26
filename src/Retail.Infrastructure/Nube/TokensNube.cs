namespace Retail.Infrastructure.Nube;

/// <param name="ClaveDeFirma">Clave privada (JWK) que se importa en Supabase. Es secreta y se descarta después.</param>
/// <param name="TokenRetail">Token del rol <c>retail_sync</c>.</param>
/// <param name="TokenAgente">Token del rol <c>agente</c>.</param>
/// <param name="Vence">Instante en que ambos tokens dejan de servir.</param>
public sealed record TokensNube(string ClaveDeFirma, string TokenRetail, string TokenAgente, DateTimeOffset Vence);
