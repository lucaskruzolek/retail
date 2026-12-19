using Retail.Application.DTOs.Gastos;

namespace Retail.App.Services;

/// <summary>
/// Diálogos modales del módulo de gastos. Desacopla la lógica de presentación (ViewModels) de la instanciación de
/// ventanas WPF, para poder probar la pantalla sin abrir ventanas.
/// </summary>
public interface IGastoDialogService
{
    /// <summary>Abre el formulario de alta. Devuelve <c>true</c> si el gasto se guardó.</summary>
    Task<bool> AbrirFormularioNuevoAsync();

    /// <summary>Abre el formulario de corrección. Devuelve <c>true</c> si el gasto se guardó.</summary>
    Task<bool> AbrirFormularioEditarAsync(GastoDto gasto);

    /// <summary>Pide confirmar la anulación de un gasto. Devuelve <c>true</c> si el usuario confirma.</summary>
    Task<bool> ConfirmarAnulacionAsync(string descripcion);
}
