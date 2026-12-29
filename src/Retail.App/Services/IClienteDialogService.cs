using Retail.Application.DTOs.Clientes;
using Retail.Application.DTOs.Liquidaciones;

namespace Retail.App.Services;

/// <summary>
/// Contrato para la interacción con diálogos y ventanas modales del padrón de clientes.
/// Desacopla la lógica de presentación (ViewModels) de la instanciación de ventanas WPF para facilitar pruebas unitarias.
/// </summary>
public interface IClienteDialogService
{
    bool Confirmar(string titulo, string mensaje);

    void MostrarError(string titulo, string mensaje);

    void MostrarInformacion(string titulo, string mensaje);

    /// <summary>
    /// Aviso flotante que se oculta solo (<see cref="IAvisoFlotanteService"/>): para confirmar una operación o dar una guía sin
    /// interrumpir. Los errores y las reglas de negocio rechazadas siguen usando los diálogos modales.
    /// </summary>
    void MostrarAviso(string mensaje, TipoAvisoFlotanteEnum tipo, TimeSpan? duracion = null);

    CrearClienteDto? MostrarDialogoCrear(Func<CrearClienteDto, Task>? onGuardarAsync = null);

    ActualizarClienteDto? MostrarDialogoModificar(ClienteDto cliente, Func<ActualizarClienteDto, Task>? onGuardarAsync = null);

    Task<CobranzaResultadoDto?> MostrarCobranzaModalAsync(ClienteDto cliente);

    /// <summary>Abre «Liquidar cuenta» (RF-39). Devuelve la liquidación registrada, o <c>null</c> si no se confirmó ninguna.</summary>
    LiquidacionDto? MostrarLiquidarCuenta(ClienteDto cliente);
}
