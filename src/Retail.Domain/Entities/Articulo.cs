using Retail.Domain.Common;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.Domain.Entities;

/// <summary>
/// Raíz de Agregado que representa a un artículo comercial, producto artesanal o servicio en el catálogo.
/// Un artículo puede ser una presentación derivada de otro (RF-21): por ejemplo, la unidad suelta de un pack.
/// </summary>
public class Articulo : BaseEntity, IAggregateRoot
{
    public string? CodigoBarras { get; set; }

    public string Descripcion { get; set; } = string.Empty;

    /// <summary>
    /// Solo cambia con <see cref="Clasificar"/> o <see cref="ActualizarDatos"/>, que registran el origen (M-30).
    /// </summary>
    public int? IdCategoria { get; private set; }

    public Categoria? Categoria { get; set; }

    /// <summary>
    /// Solo cambia con <see cref="Clasificar"/> o <see cref="ActualizarDatos"/>, que registran el origen (M-30).
    /// </summary>
    public int? IdMarca { get; private set; }

    public Marca? Marca { get; set; }

    /// <summary>
    /// Cómo se asignó la categoría (Track 6.6, sección 8.2). Tiene valor si y solo si hay categoría.
    /// </summary>
    public OrigenClasificacionEnum? OrigenCategoria { get; private set; }

    /// <summary>
    /// Cómo se asignó la marca. Con <see cref="IdMarca"/> nulo, un origen indica "Sin marca" confirmada por una
    /// persona (Track 6.5, D-18); sin origen, el artículo todavía no tiene la marca clasificada.
    /// </summary>
    public OrigenClasificacionEnum? OrigenMarca { get; private set; }

    /// <summary>
    /// Fuente principal (Track 4.3, A-16): el único ítem de catálogo cuya planilla fija el costo y el precio (A-2,
    /// RF-07). Siempre es una de las fuentes del artículo: solo cambia con <see cref="MarcarFuentePrincipal"/> y
    /// <see cref="QuitarFuentePrincipal"/>.
    /// </summary>
    public int? IdCatalogoProveedor { get; private set; }

    public CatalogoProveedor? CatalogoProveedor { get; set; }

    /// <summary>
    /// Artículo de compra del que deriva esta presentación (RF-21). Nulo si no es un derivado.
    /// </summary>
    public int? IdArticuloOrigen { get; set; }

    public Articulo? ArticuloOrigen { get; set; }

    /// <summary>
    /// Unidades de esta presentación que contiene cada unidad del origen (entero mayor o igual a 1).
    /// </summary>
    public int? UnidadesPorOrigen { get; set; }

    public ICollection<Articulo> Presentaciones { get; set; } = new List<Articulo>();

    public decimal CostoReposicion { get; set; }

    public decimal PorcentajeGanancia { get; set; }

    public decimal PrecioVenta { get; set; }

    public int StockActual { get; set; }

    public int StockMinimo { get; set; }

    /// <summary>
    /// Si el artículo participa de las alertas de stock mínimo (RF-08). En <c>false</c> el stock se sigue contando y
    /// descontando igual, pero no genera avisos: por ejemplo, un pack que solo se compra para fraccionarlo o un artículo
    /// que ya no se repone. Solo cambia con <see cref="CambiarAvisoStockBajo"/>.
    /// </summary>
    public bool AvisaStockBajo { get; private set; } = true;

    /// <summary>
    /// Si la tienda trabaja hoy con el artículo (RF-06). Uno inactivo no se ofrece en el punto de venta ni aparece en el
    /// catálogo salvo que se pida, y no genera alertas de stock. A diferencia de la baja, conserva sus códigos, fuentes y
    /// presentaciones, y se puede reactivar. Solo cambia con <see cref="CambiarEstadoActivo"/>.
    /// </summary>
    public bool EstaActivo { get; private set; } = true;

    public bool EsServicio { get; set; }

    /// <summary>
    /// Alícuota de IVA del artículo (FE-06). Una presentación derivada la hereda del origen (FE-08): solo cambia con
    /// <see cref="CambiarTratamientoIva"/> o <see cref="HeredarTratamientoIvaDe"/>.
    /// </summary>
    public TratamientoIvaEnum TratamientoIva { get; private set; } = TratamientoIvaEnum.Gravado21;

    /// <summary>
    /// Códigos de barras además del principal. Puede incluir bajas lógicas pendientes de guardar.
    /// </summary>
    public ICollection<CodigoBarrasArticulo> CodigosAdicionales { get; private set; } = new List<CodigoBarrasArticulo>();

    public ICollection<DetalleVenta> DetallesVentas { get; set; } = new List<DetalleVenta>();

    public ICollection<DetallePresupuesto> DetallesPresupuestos { get; set; } = new List<DetallePresupuesto>();

    public ICollection<DetalleCompra> DetallesCompras { get; set; } = new List<DetalleCompra>();

    public bool TieneStockBajo => !EsServicio && EstaActivo && AvisaStockBajo && StockActual <= StockMinimo;

    public bool EsDerivado => IdArticuloOrigen.HasValue;

    /// <summary>
    /// Precio de venta: costo × (1 + markup), redondeado a pesos según la política global del comercio (D-38). Nunca
    /// queda por debajo del costo: si la política redondea hacia abajo y lo haría, se usa el múltiplo superior.
    /// </summary>
    /// <param name="costoReposicion">Costo de reposición (puede tener centavos).</param>
    /// <param name="porcentajeGanancia">Markup en porcentaje.</param>
    /// <param name="redondeo">Política vigente (<see cref="ConfiguracionComercial.RedondeoPrecio"/>).</param>
    public static decimal CalcularPrecioVenta(decimal costoReposicion, decimal porcentajeGanancia, RedondeoPrecioEnum redondeo)
    {
        if (costoReposicion < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(costoReposicion), "El costo de reposición no puede ser negativo.");
        }

        if (porcentajeGanancia < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(porcentajeGanancia), "El porcentaje de ganancia no puede ser negativo.");
        }

        var precio = costoReposicion * (1m + (porcentajeGanancia / 100m));

        return ReglasMonetarias.RedondearPrecio(precio, redondeo, minimo: costoReposicion);
    }

    /// <summary>
    /// Inversa de <see cref="CalcularPrecioVenta"/> con el markup fijo: el costo (2 decimales) del que resulta el precio.
    /// Si ningún costo lo produce (la política de redondeo no admite ese precio), devuelve el más cercano al exacto.
    /// </summary>
    /// <param name="precioVenta">Precio de venta deseado; no negativo.</param>
    /// <param name="porcentajeGanancia">Markup en porcentaje; no negativo.</param>
    /// <param name="redondeo">Política de redondeo vigente.</param>
    public static decimal CalcularCostoDesdePrecio(decimal precioVenta, decimal porcentajeGanancia, RedondeoPrecioEnum redondeo)
    {
        if (precioVenta < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(precioVenta), "El precio de venta no puede ser negativo.");
        }

        if (porcentajeGanancia < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(porcentajeGanancia), "El porcentaje de ganancia no puede ser negativo.");
        }

        var exacto = precioVenta / (1m + (porcentajeGanancia / 100m));
        var costo = RedondearMoneda(exacto);
        if (CalcularPrecioVenta(costo, porcentajeGanancia, redondeo) == precioVenta)
        {
            return costo;
        }

        // El centavo del otro lado del valor exacto: con redondeo a múltiplos, medio centavo cambia de escalón.
        var alternativo = costo > exacto ? costo - 0.01m : costo + 0.01m;

        return alternativo >= 0m && CalcularPrecioVenta(alternativo, porcentajeGanancia, redondeo) == precioVenta
            ? alternativo
            : costo;
    }

    /// <summary>
    /// Inversa de <see cref="CalcularPrecioVenta"/>: el markup en porcentaje que lleva del costo al precio, exacto y
    /// sin política de redondeo. El redondeo global es solo de precios (D-38): nunca se aplica al markup.
    /// </summary>
    /// <param name="costoReposicion">Costo de reposición; mayor que cero (con costo cero el markup no está definido).</param>
    /// <param name="precioVenta">Precio de venta; no menor que el costo (no se admite un markup negativo).</param>
    public static decimal CalcularPorcentajeGanancia(decimal costoReposicion, decimal precioVenta)
    {
        if (costoReposicion <= 0m)
        {
            throw new ArgumentOutOfRangeException(
                nameof(costoReposicion),
                "El costo de reposición debe ser mayor que cero para calcular el porcentaje de ganancia.");
        }

        if (precioVenta < costoReposicion)
        {
            throw new ArgumentOutOfRangeException(nameof(precioVenta), "El precio de venta no puede ser menor que el costo.");
        }

        return ((precioVenta / costoReposicion) - 1m) * 100m;
    }

    /// <summary>
    /// Fija el precio de venta que eligió una persona y deriva el markup que lo explica. El precio queda tal cual: es un
    /// dato explícito, no un resultado calculado, así que la política de redondeo no lo toca. Se conserva hasta que
    /// cambie el costo o el markup: ese recálculo aplica el markup derivado y, ahí sí, la política.
    /// </summary>
    /// <exception cref="DomainException">El costo no es mayor que cero o el precio es menor que el costo.</exception>
    public void FijarPrecioVenta(decimal precioVenta)
    {
        if (CostoReposicion <= 0m)
        {
            throw new DomainException("No se puede fijar el precio de un artículo sin costo de reposición.");
        }

        if (precioVenta < CostoReposicion)
        {
            throw new DomainException("El precio de venta no puede ser menor que el costo.");
        }

        // Se calcula antes de asignar: el artículo no queda con un precio nuevo y un markup viejo (H-08).
        var porcentaje = CalcularPorcentajeGanancia(CostoReposicion, precioVenta);

        PorcentajeGanancia = porcentaje;
        PrecioVenta = precioVenta;
    }

    /// <summary>
    /// Costo de reposición de una presentación derivada: costo del origen dividido por las unidades que contiene (RF-21).
    /// </summary>
    public static decimal CalcularCostoPresentacion(decimal costoOrigen, int unidadesPorOrigen)
    {
        if (costoOrigen < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(costoOrigen), "El costo del artículo de origen no puede ser negativo.");
        }

        if (unidadesPorOrigen < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(unidadesPorOrigen), "Las unidades por origen deben ser al menos 1.");
        }

        return RedondearMoneda(costoOrigen / unidadesPorOrigen);
    }

    /// <summary>
    /// Indica si dos pares de costo y markup son el mismo dato con la precisión que guarda la base (2 y 4 decimales).
    /// Mientras lo sean no hay nada que recalcular, y el artículo conserva su precio (que pudo fijar una persona).
    /// </summary>
    public static bool TienenMismoCostoYMarkup(decimal costo, decimal markup, decimal otroCosto, decimal otroMarkup)
    {
        return RedondearMoneda(costo) == RedondearMoneda(otroCosto)
            && Math.Round(markup, 4, MidpointRounding.AwayFromZero) == Math.Round(otroMarkup, 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Toma el nuevo costo y recalcula el precio con el markup y la política de redondeo. Con el mismo costo no cambia
    /// nada: un precio fijado a mano (<see cref="FijarPrecioVenta"/>) solo se pierde si el costo cambia de verdad.
    /// </summary>
    public void ActualizarCostoYRecalcularPrecio(decimal nuevoCosto, RedondeoPrecioEnum redondeo)
    {
        if (nuevoCosto == CostoReposicion)
        {
            return;
        }

        // Se calcula antes de asignar: si el cálculo falla, el artículo no queda con un costo nuevo y un precio viejo (H-08).
        var nuevoPrecio = CalcularPrecioVenta(nuevoCosto, PorcentajeGanancia, redondeo);

        CostoReposicion = nuevoCosto;
        PrecioVenta = nuevoPrecio;
    }

    public void ActualizarDatos(
        string descripcion,
        int? idCategoria,
        int? idMarca,
        string? codigoBarras,
        decimal costoReposicion,
        decimal porcentajeGanancia,
        int stockActual,
        int stockMinimo,
        bool esServicio,
        RedondeoPrecioEnum redondeo,
        decimal? precioVenta = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(descripcion);
        ValidarIdentificadoresDeClasificacion(idCategoria, idMarca);

        // Edición manual (M-30): lo que cambia lo eligió una persona; lo que no cambia conserva su origen, para que
        // editar el precio no borre que la marca vino de una sugerencia aceptada. Quitar la marca a mano es "Sin
        // marca" confirmada; quitar la categoría deja el artículo sin clasificar.
        var origenCategoria = idCategoria == IdCategoria
            ? OrigenCategoria
            : idCategoria.HasValue ? OrigenClasificacionEnum.Manual : null;
        var origenMarca = idMarca == IdMarca ? OrigenMarca : OrigenClasificacionEnum.Manual;

        if (EsDerivado && esServicio)
        {
            throw new DomainException("Una presentación derivada no puede ser un servicio.");
        }

        // Todas las validaciones y el cálculo ocurren antes de asignar el primer campo (H-08).
        var codigo = ReglasCodigoBarras.ExigirCodigoDeArticulo(codigoBarras);

        // Precio manual de un servicio: su costo no es calculable (tinta, electricidad, desgaste de la máquina), así
        // que el precio es un dato de entrada y no hay costo ni markup que lo expliquen. Un producto sigue derivando
        // su precio del costo: aceptar uno manual dejaría un precio sin relación con su margen.
        if (precioVenta.HasValue && !esServicio)
        {
            throw new DomainException("Solo un servicio admite un precio de venta manual: el de un producto se calcula desde su costo.");
        }

        if (precioVenta.HasValue && precioVenta.Value <= 0m)
        {
            throw new DomainException("El precio de venta de un servicio debe ser mayor a cero.");
        }

        var costo = precioVenta.HasValue ? 0m : costoReposicion;
        var ganancia = precioVenta.HasValue ? 0m : porcentajeGanancia;

        // Editar otros datos no recalcula el precio: con el mismo costo y markup se conserva el vigente, que pudo
        // fijar una persona por fuera de la política de redondeo.
        var conservaPrecio = !EsServicio
            && TienenMismoCostoYMarkup(costo, ganancia, CostoReposicion, PorcentajeGanancia);
        var precioFinal = precioVenta.HasValue
            ? RedondearMoneda(precioVenta.Value)
            : conservaPrecio ? PrecioVenta : CalcularPrecioVenta(costo, ganancia, redondeo);

        Descripcion = descripcion.Trim();
        IdCategoria = idCategoria;
        OrigenCategoria = origenCategoria;
        IdMarca = idMarca;
        OrigenMarca = origenMarca;
        CodigoBarras = codigo;
        CostoReposicion = costo;
        PorcentajeGanancia = ganancia;
        PrecioVenta = precioFinal;
        EsServicio = esServicio;
        StockActual = esServicio ? 0 : Math.Max(0, stockActual);
        StockMinimo = esServicio ? 0 : Math.Max(0, stockMinimo);
    }

    /// <summary>
    /// Lleva los códigos adicionales al estado deseado: da de baja los que no figuran y agrega los nuevos. Los vacíos se
    /// ignoran. Que ningún otro artículo use un código lo comprueba Application, que conoce a los demás.
    /// </summary>
    public void ReemplazarCodigosAdicionales(IEnumerable<string?> codigos)
    {
        ArgumentNullException.ThrowIfNull(codigos);

        // Todo se valida antes de tocar la colección (H-08).
        var deseados = codigos
            .Select(ReglasCodigoBarras.ExigirCodigoDeArticulo)
            .OfType<string>()
            .ToList();

        if (deseados.Count > 0 && CodigoBarras == null)
        {
            throw new DomainException("Cargue el código principal antes de agregar códigos adicionales.");
        }

        var repetido = deseados.Append(CodigoBarras).OfType<string>().GroupBy(c => c).FirstOrDefault(g => g.Count() > 1);
        if (repetido != null)
        {
            throw new DomainException($"El código '{repetido.Key}' está repetido en el artículo.");
        }

        var actuales = CodigosAdicionales.Where(c => !c.IsDeleted).ToList();
        foreach (var sobrante in actuales.Where(c => !deseados.Contains(c.Codigo)))
        {
            sobrante.MarkAsDeleted();
        }

        foreach (var nuevo in deseados.Except(actuales.Select(c => c.Codigo)))
        {
            CodigosAdicionales.Add(new CodigoBarrasArticulo(nuevo));
        }
    }

    /// <summary>
    /// La baja del artículo libera también sus códigos adicionales para que otro pueda usarlos (RF-06). La colección
    /// tiene que venir cargada.
    /// </summary>
    public override void MarkAsDeleted()
    {
        base.MarkAsDeleted();
        foreach (var codigo in CodigosAdicionales.Where(c => !c.IsDeleted))
        {
            codigo.MarkAsDeleted();
        }
    }

    /// <summary>
    /// Asigna categoría y marca con el origen que indique quien confirma la clasificación (Track 6.6, sección 8.2):
    /// la incorporación de catálogo, con la sugerencia aceptada o corregida. Un origen nulo deja ese dato sin
    /// clasificar.
    /// </summary>
    public void Clasificar(
        int? idCategoria,
        OrigenClasificacionEnum? origenCategoria,
        int? idMarca,
        OrigenClasificacionEnum? origenMarca)
    {
        ValidarIdentificadoresDeClasificacion(idCategoria, idMarca);
        ValidarOrigen(origenCategoria);
        ValidarOrigen(origenMarca);

        if (idCategoria.HasValue != origenCategoria.HasValue)
        {
            throw new DomainException("La categoría y su origen se asignan juntos: no hay categoría sin origen ni origen sin categoría.");
        }

        if (idMarca.HasValue && !origenMarca.HasValue)
        {
            throw new DomainException("Una marca asignada debe indicar su origen.");
        }

        IdCategoria = idCategoria;
        OrigenCategoria = origenCategoria;
        IdMarca = idMarca;
        OrigenMarca = origenMarca;
    }

    /// <summary>
    /// Cambia solo la categoría, elegida por una persona (RF-04, cambio en lote): la marca y su origen se conservan.
    /// El rubro se deriva de la categoría. Si ya es la suya, no cambia nada, ni siquiera el origen (M-30).
    /// </summary>
    public void CambiarCategoria(int idCategoria)
    {
        ValidarIdentificadoresDeClasificacion(idCategoria, idMarca: null);

        if (IdCategoria == idCategoria)
        {
            return;
        }

        IdCategoria = idCategoria;
        OrigenCategoria = OrigenClasificacionEnum.Manual;
    }

    /// <summary>
    /// Hace principal una fuente que ya es de este artículo (A-16, J1) y toma su costo, porque solo la principal fija
    /// el costo (A-2). La fuente anterior, si había, sigue siendo fuente (J2). Las presentaciones derivadas las
    /// recalcula Application, que las conoce. Un servicio no tiene fuentes, así que tampoco principal.
    /// </summary>
    public void MarcarFuentePrincipal(CatalogoProveedor fuente, RedondeoPrecioEnum redondeo)
    {
        ArgumentNullException.ThrowIfNull(fuente);

        if (EsServicio)
        {
            throw new DomainException($"El servicio '{Descripcion}' no puede tener fuente principal: un servicio no se compra.");
        }

        if (fuente.Id <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fuente), "La fuente principal debe ser un ítem de catálogo ya guardado.");
        }

        if (!fuente.EsFuenteDe(this))
        {
            throw new DomainException(
                $"El ítem '{fuente.CodigoProveedor}' no es fuente de este artículo: vincúlelo antes de marcarlo como principal.");
        }

        ActualizarCostoYRecalcularPrecio(fuente.CostoReposicion, redondeo);
        IdCatalogoProveedor = fuente.Id;
    }

    /// <summary>
    /// Deja el artículo sin fuente principal; conserva el último costo. No se elige otra sola (J5).
    /// </summary>
    public void QuitarFuentePrincipal()
    {
        IdCatalogoProveedor = null;
        CatalogoProveedor = null;
    }

    /// <summary>
    /// Convierte este artículo en una presentación derivada del origen indicado y toma de él su costo (RF-21).
    /// Las reglas que miran a otros artículos (por ejemplo, que el origen no se dé de baja) viven en Application.
    /// </summary>
    public void DefinirComoPresentacionDe(Articulo origen, int unidadesPorOrigen, RedondeoPrecioEnum redondeo)
    {
        ArgumentNullException.ThrowIfNull(origen);

        if (unidadesPorOrigen < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(unidadesPorOrigen), "Las unidades por origen deben ser al menos 1.");
        }

        if (ReferenceEquals(origen, this) || (Id > 0 && origen.Id == Id))
        {
            throw new DomainException("Un artículo no puede ser presentación derivada de sí mismo.");
        }

        if (origen.EsDerivado)
        {
            throw new DomainException("El artículo de origen ya es una presentación derivada: la derivación es de un solo nivel.");
        }

        if (IdCatalogoProveedor.HasValue)
        {
            throw new DomainException("Un artículo vinculado a un catálogo de proveedor no puede ser una presentación derivada.");
        }

        if (EsServicio || origen.EsServicio)
        {
            throw new DomainException("Ni la presentación derivada ni su artículo de origen pueden ser servicios.");
        }

        if (Presentaciones.Count > 0)
        {
            throw new DomainException("Un artículo que ya es origen de otras presentaciones no puede ser, a su vez, una presentación derivada.");
        }

        var costoDerivado = CalcularCostoPresentacion(origen.CostoReposicion, unidadesPorOrigen);
        ActualizarCostoYRecalcularPrecio(costoDerivado, redondeo);

        IdArticuloOrigen = origen.Id;
        ArticuloOrigen = origen;
        UnidadesPorOrigen = unidadesPorOrigen;
        TratamientoIva = origen.TratamientoIva;
    }

    /// <summary>
    /// Cambia la alícuota de IVA del artículo (FE-06). Una presentación derivada no la elige: la hereda del origen
    /// (FE-08). Si este artículo es origen de presentaciones, Application las actualiza con
    /// <see cref="HeredarTratamientoIvaDe"/>, igual que recalcula su costo con <see cref="RecalcularCostoDesdeOrigen"/>.
    /// </summary>
    /// <exception cref="DomainException">El tratamiento no está definido o el artículo es una presentación derivada.</exception>
    public void CambiarTratamientoIva(TratamientoIvaEnum tratamiento)
    {
        if (!Enum.IsDefined(tratamiento))
        {
            throw new DomainException("El tratamiento de IVA no es válido.");
        }

        if (EsDerivado)
        {
            throw new DomainException("El tratamiento de IVA se hereda del artículo de origen: cámbielo en el origen.");
        }

        TratamientoIva = tratamiento;
    }

    /// <summary>
    /// Copia el tratamiento de IVA del artículo de origen (FE-08). Lo invoca Application para cada presentación cuando
    /// cambia el IVA del origen.
    /// </summary>
    /// <exception cref="DomainException">El artículo dado no es el origen de esta presentación.</exception>
    public void HeredarTratamientoIvaDe(Articulo origen)
    {
        ArgumentNullException.ThrowIfNull(origen);

        if (!EsDerivado || origen.Id != IdArticuloOrigen)
        {
            throw new DomainException("Solo una presentación puede heredar el tratamiento de IVA, y únicamente de su artículo de origen.");
        }

        TratamientoIva = origen.TratamientoIva;
    }

    /// <summary>
    /// Recalcula el costo de la presentación a partir del nuevo costo del origen y su precio con el markup propio.
    /// Pisa un costo editado a mano: es el comportamiento acordado (RF-21).
    /// </summary>
    public void RecalcularCostoDesdeOrigen(decimal costoOrigen, RedondeoPrecioEnum redondeo)
    {
        if (!EsDerivado || UnidadesPorOrigen is not int unidadesPorOrigen)
        {
            throw new InvalidOperationException("Solo una presentación derivada puede recalcular su costo desde un artículo de origen.");
        }

        ActualizarCostoYRecalcularPrecio(CalcularCostoPresentacion(costoOrigen, unidadesPorOrigen), redondeo);
    }

    /// <summary>Activa o desactiva las alertas de stock mínimo del artículo (RF-08), sin tocar su stock.</summary>
    public void CambiarAvisoStockBajo(bool avisar)
    {
        AvisaStockBajo = avisar;
    }

    /// <summary>Marca el artículo como inactivo o lo reactiva (RF-06), sin tocar su stock ni sus precios.</summary>
    public void CambiarEstadoActivo(bool activo)
    {
        EstaActivo = activo;
    }

    public void DescontarStock(int cantidad)
    {
        VerificarStockDisponible(cantidad);

        StockActual -= cantidad;
    }

    /// <summary>
    /// Verifica, sin modificar el artículo, que se puedan descontar <paramref name="cantidad"/> unidades.
    /// Permite validar todos los artículos de una operación antes de mutar cualquiera de ellos.
    /// </summary>
    public void VerificarStockDisponible(int cantidad)
    {
        ValidarMovimientoDeStock(cantidad);

        if (cantidad > StockActual)
        {
            throw new StockInsuficienteException(Id, StockActual, cantidad);
        }
    }

    public void IncrementarStock(int cantidad)
    {
        ValidarMovimientoDeStock(cantidad);

        StockActual = checked(StockActual + cantidad);
    }

    private void ValidarMovimientoDeStock(int cantidad)
    {
        if (cantidad < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(cantidad), "La cantidad debe ser al menos 1.");
        }

        if (EsServicio)
        {
            throw new DomainException("Un servicio no maneja stock.");
        }
    }

    /// <summary>
    /// Redondeo de los costos del artículo (el costo de una presentación): 2 decimales, alejándose del cero en el punto
    /// medio (D-06). El precio de venta se redondea aparte, a pesos (D-38).
    /// </summary>
    private static decimal RedondearMoneda(decimal importe)
    {
        return ReglasMonetarias.Redondear(importe);
    }

    private static void ValidarIdentificadoresDeClasificacion(int? idCategoria, int? idMarca)
    {
        if (idCategoria.HasValue && idCategoria.Value <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(idCategoria), "La categoría debe ser válida.");
        }

        if (idMarca.HasValue && idMarca.Value <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(idMarca), "La marca debe ser válida.");
        }
    }

    private static void ValidarOrigen(OrigenClasificacionEnum? origen)
    {
        if (origen.HasValue && !Enum.IsDefined(origen.Value))
        {
            throw new ArgumentOutOfRangeException(nameof(origen), "El origen de la clasificación no es válido.");
        }
    }
}
