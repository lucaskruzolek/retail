namespace Retail.Application.Interfaces.Infrastructure;

/// <summary>
/// Puerto que verifica la firma ECDSA del manifiesto con la clave pública compilada en la aplicación (AU-4).
/// </summary>
public interface IVerificadorFirma
{
    bool EsValida(byte[] contenido, byte[] firma);
}
