namespace Retail.App.Services;

/// <summary>Cómo terminó una importación desde la nube.</summary>
public enum EstadoSincronizacionNubeEnum
{
    NoConfigurada,

    SinNovedades,

    /// <summary>Se importó al menos una lista o un presupuesto: las pantallas deben volver a consultar.</summary>
    ConNovedades,

    SinConexion
}
