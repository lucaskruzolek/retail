namespace Retail.App.ViewModels.Clientes;

/// <summary>
/// Estado de la consulta del padrón de ARCA dentro del formulario de cliente (RF-34, PA-07).
/// Es un estado de presentación: el Dominio y la Aplicación solo conocen el resultado de la consulta.
/// </summary>
public enum EstadoConsultaArcaEnum
{
    /// <summary>Sin servicio disponible, tipo distinto de CUIT o CUIT inválido: el botón no se puede usar.</summary>
    Deshabilitada,

    /// <summary>CUIT válido: se puede consultar.</summary>
    Lista,

    /// <summary>Consulta en curso.</summary>
    Consultando,

    /// <summary>ARCA devolvió los datos completos y se precargó el formulario.</summary>
    Precargado,

    /// <summary>ARCA devolvió datos con advertencias (clave inactiva o datos parciales).</summary>
    ConAdvertencia,

    /// <summary>ARCA no tiene registrado el CUIT.</summary>
    SinResultado,

    /// <summary>No se pudo consultar (red, certificado, facturación inactiva). El usuario carga a mano o reintenta.</summary>
    Error
}
