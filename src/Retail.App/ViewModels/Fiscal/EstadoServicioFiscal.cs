namespace Retail.App.ViewModels.Fiscal;

/// <summary>
/// Estado del servicio fiscal que muestra el indicador de salud del menú lateral (IU-07, FE-31): decide el texto y el
/// color. <see cref="Desconocido"/> es el estado previo al primer sondeo: el indicador no se muestra.
/// </summary>
public enum EstadoServicioFiscal
{
    Desconocido = 0,

    /// <summary>Sin CUIT cargado: las ventas se registran sin comprobante (FE-31).</summary>
    Inactivo = 1,

    /// <summary>El sidecar de ARCA responde.</summary>
    Disponible = 2,

    /// <summary>El sidecar no responde: las ventas quedan en contingencia hasta que vuelva.</summary>
    NoDisponible = 3
}
