namespace Retail.Domain.Enums;

/// <summary>
/// Ciclo de vida de un comprobante fiscal (Módulo 5.2, FE-16/FE-17). El estado distingue lo que es seguro de lo que
/// no: un comprobante sin número reservado jamás se emitió, y uno con número reservado puede haber sido autorizado
/// por ARCA aunque la respuesta no haya llegado.
/// </summary>
public enum EstadoComprobanteFiscalEnum
{
    /// <summary>Sin número reservado: es seguro que ARCA no lo emitió. Puede reintentarse sin riesgo de duplicar.</summary>
    PendienteDeEmision = 1,

    /// <summary>
    /// Con número reservado y sin respuesta concluyente: no se sabe si ARCA lo autorizó. Nunca cambia sus datos y se
    /// resuelve consultando a ARCA (conciliación).
    /// </summary>
    Incierto = 2,

    /// <summary>ARCA lo autorizó: tiene número, CAE y vencimiento. Estado final.</summary>
    Autorizado = 3,

    /// <summary>ARCA lo rechazó con certeza; el número se liberó. Puede rearmarse con otro tipo o receptor.</summary>
    Rechazado = 4
}
