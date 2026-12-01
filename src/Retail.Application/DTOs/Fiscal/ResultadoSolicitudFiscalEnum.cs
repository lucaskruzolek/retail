namespace Retail.Application.DTOs.Fiscal;

/// <summary>
/// Cómo terminó una solicitud de CAE, ya interpretada por la capa anticorrupción (FE-14, sección 6.2 del plan). La
/// distinción central es la certeza: <see cref="Rechazado"/> y <see cref="NoEnviado"/> garantizan que el número no
/// se autorizó; <see cref="Incierto"/> no garantiza nada y obliga a consultar antes de reintentar.
/// </summary>
public enum ResultadoSolicitudFiscalEnum
{
    /// <summary>ARCA otorgó el CAE.</summary>
    Autorizado = 1,

    /// <summary>ARCA rechazó la solicitud con certeza (datos inválidos): el número no quedó autorizado.</summary>
    Rechazado = 2,

    /// <summary>
    /// ARCA respondió que el número no es el próximo a autorizar (error 10016). No es un rechazo: otro proceso pudo
    /// haber autorizado ese número para esta misma venta, así que hay que consultarlo.
    /// </summary>
    NumeroOcupado = 3,

    /// <summary>La solicitud no llegó al sidecar (conexión rechazada): es seguro que no se emitió nada.</summary>
    NoEnviado = 4,

    /// <summary>No se sabe qué pasó (timeout, error de red o SOAP, respuesta ilegible): hay que conciliar.</summary>
    Incierto = 5
}
