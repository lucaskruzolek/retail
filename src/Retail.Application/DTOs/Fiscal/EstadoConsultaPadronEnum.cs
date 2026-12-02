namespace Retail.Application.DTOs.Fiscal;

/// <summary>Resultado de consultar un CUIT en el padrón de ARCA (Módulo 5.6, PA-08).</summary>
public enum EstadoConsultaPadronEnum
{
    /// <summary>ARCA informó los datos del contribuyente: <see cref="ResultadoConsultaPadronDto.Datos"/> tiene valor.</summary>
    Encontrado = 1,

    /// <summary>ARCA respondió, pero no tiene datos para ese CUIT.</summary>
    NoEncontrado = 2,

    /// <summary>No se pudo consultar (sin facturación activa, CUIT inválido, sidecar caído o ARCA sin respuesta).</summary>
    NoDisponible = 3
}
