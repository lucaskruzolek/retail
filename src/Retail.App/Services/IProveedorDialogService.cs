using Retail.App.ViewModels.Proveedores;
using Retail.Application.DTOs.Clasificacion;
using Retail.Application.DTOs.Proveedores;

namespace Retail.App.Services;

/// <summary>
/// Contrato para la interacción con diálogos y ventanas modales del módulo de Proveedores.
/// Desacopla la lógica de presentación (ViewModels) de la instanciación de ventanas WPF.
/// </summary>
public interface IProveedorDialogService
{
    /// <summary>Abre el formulario modal de alta de proveedor. Retorna true si se guardó exitosamente.</summary>
    Task<bool> AbrirFormularioNuevoProveedorAsync();

    /// <summary>Abre el formulario modal de edición de proveedor. Retorna true si se guardó exitosamente.</summary>
    Task<bool> AbrirFormularioEditarProveedorAsync(ProveedorDto proveedor);

    /// <summary>Abre el diálogo modal asistido para vincular un ítem mayorista a un artículo existente en tienda (RF-05).</summary>
    Task<bool> AbrirSelectorVinculacionArticuloAsync(CatalogoProveedorDto itemCatalogo);

    /// <summary>Muestra un diálogo de confirmación de baja lógica. Retorna true si el usuario confirma.</summary>
    Task<bool> ConfirmarEliminacionAsync(string razonSocial);

    /// <summary>Abre la ventana del importador de catálogos para el proveedor dado (o catálogo general si es null).</summary>
    Task AbrirImportadorCatalogosAsync(ProveedorDto? proveedor = null);

    /// <summary>Abre el diálogo modal de equivalencias de clasificación del proveedor (Track 6.6, P6-7).</summary>
    Task AbrirEquivalenciasProveedorAsync(ProveedorDto proveedor);

    /// <summary>
    /// Abre el diálogo que ofrece asociar los valores del proveedor sin equivalencia antes de clasificar su catálogo
    /// (Track 6.6, M-80). Devuelve <c>true</c> si el usuario eligió "Clasificar catálogo" y <c>false</c> si canceló.
    /// </summary>
    Task<bool> AbrirAsociarValoresCatalogoAsync(ProveedorDto proveedor, IReadOnlyList<ValorSinTraducirDto> valores);

    /// <summary>Abre el diálogo modal de importación de planillas de un distribuidor. Retorna el resultado si se importó.</summary>
    Task<ResultadoImportacionDto?> AbrirImportarPlanillaAsync(ProveedorDto proveedor);

    /// <summary>
    /// Muestra qué ítems agregó y qué precios cambió una importación. Se abre sobre el diálogo de importación.
    /// </summary>
    void MostrarDetalleImportacion(ResultadoImportacionDto resultado);

    /// <summary>
    /// Abre el diálogo para cargar a mano un ítem en el catálogo del proveedor. Devuelve el ítem creado, o <c>null</c> si
    /// el usuario canceló.
    /// </summary>
    Task<CatalogoProveedorDto?> AbrirNuevoItemCatalogoAsync(ProveedorDto proveedor);

    /// <summary>Abre el diálogo para corregir un ítem del catálogo. Devuelve <c>true</c> si se guardaron cambios.</summary>
    Task<bool> AbrirEditarItemCatalogoAsync(CatalogoProveedorDto item);

    /// <summary>Pide confirmar la baja de un ítem del catálogo. Retorna true si el usuario confirma.</summary>
    Task<bool> ConfirmarEliminacionItemCatalogoAsync(CatalogoProveedorDto item);

    /// <summary>
    /// Abre el modal de incorporación con el ViewModel ya inicializado por la pantalla (G5 del Track 4.3): calcula las
    /// sugerencias con el diálogo abierto y las cancela al cerrarlo. Devuelve <c>true</c> si el usuario confirmó; la
    /// incorporación la guarda quien lo abre, con <see cref="IncorporarArticulosModalViewModel.ObtenerDto"/>.
    /// </summary>
    bool MostrarIncorporacion(IncorporarArticulosModalViewModel modal);

    /// <summary>
    /// Aviso flotante que se oculta solo (<see cref="IAvisoFlotanteService"/>): para confirmar una operación o dar una guía sin
    /// interrumpir. Los errores y las reglas de negocio rechazadas siguen usando los diálogos modales.
    /// </summary>
    void MostrarAviso(string mensaje, TipoAvisoFlotanteEnum tipo, TimeSpan? duracion = null);
}
