using Retail.App.ViewModels.Articulos;
using Retail.Application.DTOs.Articulos;
using Retail.Application.DTOs.Proveedores;
using Retail.Domain.Enums;

namespace Retail.App.Services;

/// <summary>
/// Contrato para la interacción con diálogos y ventanas modales del catálogo de artículos.
/// Desacopla la lógica de presentación (ViewModels) de la instanciación de ventanas WPF para facilitar pruebas unitarias.
/// </summary>
public interface IArticuloDialogService
{
    bool Confirmar(string titulo, string mensaje);

    void MostrarError(string titulo, string mensaje);

    void MostrarInformacion(string titulo, string mensaje);

    /// <summary>
    /// Aviso flotante que se oculta solo (<see cref="IAvisoFlotanteService"/>): para confirmar una operación o dar una guía sin
    /// interrumpir. Los errores y las reglas de negocio rechazadas siguen usando los diálogos modales.
    /// </summary>
    void MostrarAviso(string mensaje, TipoAvisoFlotanteEnum tipo, TimeSpan? duracion = null);

    /// <param name="porcentajeGananciaPredeterminado">Markup con el que arranca el alta (el que configuró el Gerente).</param>
    CrearArticuloDto? MostrarDialogoCrear(
        IReadOnlyList<CategoriaDto> categorias,
        IReadOnlyList<MarcaDto> marcas,
        Func<CrearArticuloDto, Task>? onGuardarAsync = null,
        RedondeoPrecioEnum redondeoPrecio = RedondeoPrecioEnum.EnteroMasCercano,
        decimal porcentajeGananciaPredeterminado = Domain.Entities.ConfiguracionComercial.PorcentajeGananciaPredeterminadoDeFabrica);

    /// <summary>
    /// Alta con datos ya cargados (ver <see cref="SolicitudAltaArticulo"/>). Devuelve falso si se canceló.
    /// </summary>
    bool MostrarDialogoCrearPrecargado(SolicitudAltaArticulo solicitud, Func<CrearArticuloDto, Task> onGuardarAsync);

    /// <summary>
    /// Edición del artículo con sus fuentes de la base (Track 4.3, A-19, M5). Devuelve los datos guardados o null si
    /// se canceló.
    /// </summary>
    ActualizarArticuloDto? MostrarDialogoModificar(
        ArticuloDto articulo,
        IReadOnlyList<FuenteArticuloDto> fuentes,
        IReadOnlyList<CategoriaDto> categorias,
        IReadOnlyList<MarcaDto> marcas,
        Func<ActualizarArticuloDto, Task>? onGuardarAsync = null,
        RedondeoPrecioEnum redondeoPrecio = RedondeoPrecioEnum.EnteroMasCercano);

    /// <summary>
    /// Selector de "Agregar fuente" (Track 4.3, A-19): oculta los ítems que el formulario ya tiene, deshabilita los
    /// de otro artículo (A-1) y admite los de este mismo artículo quitados sin guardar (M6). Devuelve el ítem
    /// elegido o null si se canceló.
    /// </summary>
    Task<CatalogoProveedorDto?> AbrirSelectorCatalogoProveedorAsync(
        ContextoSelectorFuente contexto,
        string? textoInicial = null,
        int? idProveedor = null);

    /// <summary>
    /// Alta de una presentación derivada del artículo indicado (RF-21). Devuelve los datos guardados o null si se canceló.
    /// </summary>
    CrearPresentacionDto? MostrarDialogoCrearPresentacion(
        ArticuloDto origen,
        Func<CrearPresentacionDto, Task>? onGuardarAsync = null,
        RedondeoPrecioEnum redondeoPrecio = RedondeoPrecioEnum.EnteroMasCercano);

    /// <summary>
    /// Elección de rubro y categoría para un grupo de artículos (RF-04). Devuelve la categoría o null si se canceló.
    /// </summary>
    int? MostrarDialogoCambiarCategoria(
        string titulo,
        string cantidadArticulos,
        IReadOnlyList<RubroDto> rubros,
        IReadOnlyList<CategoriaDto> categorias,
        int? idRubroInicial);

    /// <summary>
    /// Fraccionamiento del origen en la presentación indicada (RF-21). Devuelve las unidades obtenidas o null si se canceló.
    /// </summary>
    int? MostrarDialogoFraccionar(
        ArticuloDto derivado,
        ArticuloDto origen,
        Func<FraccionarDto, Task<int>>? onConfirmarAsync = null);
}
