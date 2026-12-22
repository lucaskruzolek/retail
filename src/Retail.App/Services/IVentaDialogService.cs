using Retail.Application.DTOs.Clientes;
using Retail.Application.DTOs.Common;

namespace Retail.App.Services;

/// <summary>
/// Contrato para el despacho de diálogos y ventanas modales de la terminal de mostrador (POS).
/// Desacopla la lógica de presentación (ViewModels) de la instanciación de ventanas WPF para facilitar pruebas unitarias.
/// </summary>
public interface IVentaDialogService
{
    /// <summary>
    /// Abre el modal de cobro. Devuelve los pagos y las opciones elegidas (imprimir, facturar), o <c>null</c> si el cajero
    /// cancela. <paramref name="opcionesFacturacion"/> dice si el check <i>Facturar</i> se muestra y con qué política se sugiere.
    /// </summary>
    Task<ResultadoCobro?> MostrarCobroModalAsync(decimal totalVenta, ClienteDto? cliente, OpcionesFacturacionCobro opcionesFacturacion);

    Task<ClienteDto?> MostrarSeleccionarClienteModalAsync(ClienteDto? clienteActual);

    /// <summary>
    /// Abre el diálogo de descuento sobre <paramref name="importe"/> (RF-38). Devuelve lo elegido, o <c>null</c> si se cancela.
    /// </summary>
    ResultadoDescuento? MostrarDescuento(string titulo, decimal importe, DescuentoDto? actual);

    bool Confirmar(string titulo, string mensaje);

    /// <summary>Abre el cuadro de Windows para guardar la factura en PDF. Devuelve la ruta elegida, o <c>null</c> si se cancela.</summary>
    string? ElegirRutaFacturaPdf(string nombreSugerido);

    void MostrarInformacion(string titulo, string mensaje);

    /// <summary>
    /// Aviso flotante que se oculta solo (<see cref="IAvisoFlotanteService"/>): para confirmar una operación o dar una guía sin
    /// interrumpir. Los errores y las reglas de negocio rechazadas siguen usando los diálogos modales.
    /// </summary>
    void MostrarAviso(string mensaje, TipoAvisoFlotanteEnum tipo, TimeSpan? duracion = null);

    void MostrarAlerta(string titulo, string mensaje);

    void MostrarError(string titulo, string mensaje);
}
