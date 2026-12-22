using Retail.Domain.Common;
using Retail.Domain.Exceptions;

namespace Retail.Domain.Entities;

/// <summary>
/// Catálogo de precios y códigos de distribución importados desde planillas de proveedores.
/// </summary>
public class CatalogoProveedor : BaseEntity
{
    /// <summary>
    /// Longitud máxima del código del proveedor; coincide con la columna codigo_proveedor.
    /// </summary>
    public const int LongitudMaximaCodigo = 50;

    /// <summary>
    /// Longitud máxima de la descripción del proveedor; coincide con la columna descripcion_proveedor.
    /// </summary>
    public const int LongitudMaximaDescripcion = 200;

    /// <summary>
    /// Longitud máxima del código de barras; coincide con la columna codigo_barras.
    /// </summary>
    public const int LongitudMaximaCodigoBarras = 50;

    public int IdProveedor { get; set; }

    public Proveedor? Proveedor { get; set; }

    public string CodigoProveedor { get; set; } = string.Empty;

    public string? CodigoBarras { get; set; }

    public string DescripcionProveedor { get; set; } = string.Empty;

    public decimal CostoReposicion { get; set; }

    public DateTime FechaActualizacion { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Verdadero si un usuario cargó el ítem a mano. La primera planilla que trae su código lo absorbe
    /// (<see cref="ActualizarPrecio"/>) y pasa a falso. Sirve para que la fecha de la última planilla no cuente los
    /// ítems manuales.
    /// </summary>
    public bool EsCargaManual { get; private set; }

    /// <summary>
    /// Rubro con que el proveedor clasifica el ítem en su planilla, tal como lo escribe (Track 6.6, M-12). Es un
    /// dato para mostrar y la entrada de sus equivalencias; nunca la categoría del artículo.
    /// </summary>
    public string? RubroProveedor { get; private set; }

    /// <summary>
    /// Categoría o familia con que el proveedor clasifica el ítem, tal como la escribe (M-12).
    /// </summary>
    public string? CategoriaProveedor { get; private set; }

    /// <summary>
    /// Marca que el proveedor informa en una columna propia, tal como la escribe (M-12).
    /// </summary>
    public string? MarcaProveedor { get; private set; }

    /// <summary>
    /// Categoría del comercio que las reglas vigentes sugieren para este ítem (Track 6.6, M-72). Es un dato derivado y
    /// descartable: nunca llega sola al artículo (M-73). Con <see cref="FechaClasificacion"/> y sin categoría, ninguna
    /// regla reconoce el ítem (M-74). Sin navegación: los ids bastan para el dominio.
    /// </summary>
    public int? IdCategoriaSugerida { get; private set; }

    /// <summary>
    /// Marca del comercio que las reglas vigentes sugieren para este ítem (M-72); derivada y descartable como
    /// <see cref="IdCategoriaSugerida"/>.
    /// </summary>
    public int? IdMarcaSugerida { get; private set; }

    /// <summary>
    /// Momento (UTC) en que el motor procesó el ítem. Nula = pendiente: el motor no lo vio o cambiaron sus datos de
    /// origen. Con fecha y sin categoría = ninguna regla lo reconoce (M-74).
    /// </summary>
    public DateTime? FechaClasificacion { get; private set; }

    public bool ClasificacionPendiente => FechaClasificacion is null;

    /// <summary>
    /// Crea un ítem del catálogo del proveedor, ya sea desde una fila de planilla o por carga manual. Valida y
    /// normaliza todo antes de construir, así un dato inválido nunca deja un ítem a medias. La clasificación sugerida
    /// queda pendiente (M-74).
    /// </summary>
    public static CatalogoProveedor Crear(
        int idProveedor,
        string codigoProveedor,
        string descripcion,
        decimal costoReposicion,
        string? codigoBarras,
        string? rubroProveedor,
        string? categoriaProveedor,
        string? marcaProveedor,
        bool esCargaManual)
    {
        if (idProveedor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(idProveedor), "El proveedor del ítem debe ser un identificador válido.");
        }

        // Código y descripción solo se recortan, como en ActualizarPrecio: el código es la clave con que la planilla
        // vuelve a encontrar el ítem, y una descripción con los espacios internos cambiados se leería como un cambio
        // en cada reimportación y dejaría la clasificación pendiente (M-74).
        var codigoNormalizado = (codigoProveedor ?? string.Empty).Trim();
        if (codigoNormalizado.Length == 0)
        {
            throw new DomainException("El código del proveedor es obligatorio.");
        }

        if (codigoNormalizado.Length > LongitudMaximaCodigo)
        {
            throw new DomainException($"El código '{codigoNormalizado}' supera los {LongitudMaximaCodigo} caracteres.");
        }

        var datos = NormalizarDatosEditables(descripcion, costoReposicion, codigoBarras);

        var textos = NormalizarTextosDeClasificacion(rubroProveedor, categoriaProveedor, marcaProveedor);

        return new CatalogoProveedor
        {
            IdProveedor = idProveedor,
            CodigoProveedor = codigoNormalizado,
            DescripcionProveedor = datos.Descripcion,
            CostoReposicion = costoReposicion,
            CodigoBarras = datos.CodigoBarras,
            FechaActualizacion = DateTime.UtcNow,
            RubroProveedor = textos.Rubro,
            CategoriaProveedor = textos.Categoria,
            MarcaProveedor = textos.Marca,
            EsCargaManual = esCargaManual
        };
    }

    /// <summary>
    /// Da de baja el ítem (borrado lógico). Un ítem que es fuente de un artículo no se puede dar de baja: el filtro
    /// global ocultaría el ítem y el artículo quedaría con un vínculo hacia un registro invisible. Primero hay que
    /// desvincularlo. Si ya estaba dado de baja no hace nada.
    /// </summary>
    public void DarDeBaja()
    {
        if (IsDeleted)
        {
            return;
        }

        if (EstaVinculado)
        {
            throw new DomainException(
                $"El ítem '{CodigoProveedor}' es fuente de un artículo de la tienda. Desvincúlelo desde el artículo antes de eliminarlo.");
        }

        MarkAsDeleted();
    }

    /// <summary>
    /// Artículos que tienen este ítem como fuente principal (A-16). El índice único filtrado de ARTICULOS admite a lo
    /// sumo uno activo.
    /// </summary>
    public ICollection<Articulo> Articulos { get; set; } = new List<Articulo>();

    /// <summary>
    /// Artículo del que este ítem es fuente, principal o adicional (Track 4.3, A-1 y A-16). Nulo si el ítem no está
    /// vinculado. Solo cambia con <see cref="AsignarArticulo"/> y <see cref="LiberarArticulo"/>.
    /// </summary>
    public int? IdArticulo { get; private set; }

    public Articulo? Articulo { get; private set; }

    public bool EstaVinculado => IdArticulo.HasValue || Articulo is not null;

    /// <summary>
    /// Indica si este ítem es fuente del artículo. Compara también la instancia: un artículo recién incorporado no
    /// tiene id hasta el SaveChanges.
    /// </summary>
    public bool EsFuenteDe(Articulo articulo)
    {
        ArgumentNullException.ThrowIfNull(articulo);

        return ReferenceEquals(Articulo, articulo) || (articulo.Id > 0 && IdArticulo == articulo.Id);
    }

    /// <summary>
    /// Registra este ítem como fuente del artículo (J1). Un ítem es fuente de un solo artículo (A-1) y nunca de una
    /// presentación derivada (RF-21) ni de un servicio, que no se compra a un proveedor (RF-04: fotocopias, anillados).
    /// Volver a asignarlo al mismo artículo no cambia nada. La navegación se asigna
    /// junto con el id para que EF Core complete la FK de un artículo nuevo, por eso los dos deben pertenecer a la
    /// misma unidad de trabajo.
    /// </summary>
    public void AsignarArticulo(Articulo articulo)
    {
        ArgumentNullException.ThrowIfNull(articulo);

        if (articulo.EsDerivado)
        {
            throw new DomainException("Una presentación derivada no puede vincularse a un catálogo de proveedor: solo se vincula su artículo de origen.");
        }

        if (articulo.EsServicio)
        {
            throw new DomainException($"El servicio '{articulo.Descripcion}' no puede tener fuentes de proveedor: un servicio no se compra.");
        }

        if (EsFuenteDe(articulo))
        {
            return;
        }

        if (EstaVinculado)
        {
            throw new DomainException(
                $"El ítem '{CodigoProveedor}' ya es fuente de otro artículo. Desvincúlelo antes de vincularlo a otro.");
        }

        Articulo = articulo;
        IdArticulo = articulo.Id > 0 ? articulo.Id : null;
    }

    /// <summary>
    /// Deja el ítem sin artículo (J5). Si era la fuente principal, Application también se la quita al artículo.
    /// </summary>
    public void LiberarArticulo()
    {
        IdArticulo = null;
        Articulo = null;
    }

    /// <summary>
    /// Guarda lo que el motor sugirió y fecha la clasificación (M-72, M-74). Un id nulo significa que ninguna regla
    /// reconoció la categoría o la marca; que el destino exista y esté activo lo verifica la capa de Aplicación.
    /// </summary>
    public void RegistrarClasificacionSugerida(int? idCategoria, int? idMarca)
    {
        if (idCategoria is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(idCategoria), "La categoría sugerida debe ser un identificador válido.");
        }

        if (idMarca is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(idMarca), "La marca sugerida debe ser un identificador válido.");
        }

        IdCategoriaSugerida = idCategoria;
        IdMarcaSugerida = idMarca;
        FechaClasificacion = DateTime.UtcNow;
    }

    /// <summary>
    /// Actualiza el ítem con una fila de la planilla. Un texto vacío conserva el valor anterior: una planilla que no
    /// trae esa columna no borra lo que trajo otra. Todo se valida antes de asignar, para que una fila con error no
    /// quede a medio actualizar (atomicidad por fila del importador, Ley 9 de persistencia). Si cambia la descripción, el
    /// código de barras o un texto del proveedor, la clasificación queda pendiente (M-74); si cambia solo el costo, se
    /// conserva. Un ítem de carga manual queda absorbido por la planilla: deja de ser manual.
    /// </summary>
    public void ActualizarPrecio(
        decimal nuevoCosto,
        string? descripcion = null,
        string? codigoBarras = null,
        string? rubroProveedor = null,
        string? categoriaProveedor = null,
        string? marcaProveedor = null)
    {
        if (nuevoCosto <= 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(nuevoCosto), "El costo de reposición debe ser estrictamente positivo.");
        }

        var textos = NormalizarTextosDeClasificacion(rubroProveedor, categoriaProveedor, marcaProveedor);
        var cambiaOrigen = CambianLosTextosDeClasificacion(textos);

        CostoReposicion = nuevoCosto;
        FechaActualizacion = DateTime.UtcNow;
        EsCargaManual = false;

        if (!string.IsNullOrWhiteSpace(descripcion))
        {
            var descripcionNormalizada = descripcion.Trim();
            cambiaOrigen |= descripcionNormalizada != DescripcionProveedor;
            DescripcionProveedor = descripcionNormalizada;
        }

        if (!string.IsNullOrWhiteSpace(codigoBarras))
        {
            var codigoNormalizado = codigoBarras.Trim();
            cambiaOrigen |= codigoNormalizado != CodigoBarras;
            CodigoBarras = codigoNormalizado;
        }

        AsignarTextosDeClasificacion(textos);

        if (cambiaOrigen)
        {
            DejarClasificacionPendiente();
        }
    }

    /// <summary>
    /// Registra el rubro, la categoría y la marca que trae la planilla para un ítem nuevo, que todavía no pasa por
    /// <see cref="ActualizarPrecio"/> (Track 6.6, M-12). Un texto vacío conserva el valor anterior; los tres se validan
    /// antes de asignar alguno.
    /// </summary>
    public void ActualizarClasificacionDelProveedor(string? rubroProveedor, string? categoriaProveedor, string? marcaProveedor)
    {
        var textos = NormalizarTextosDeClasificacion(rubroProveedor, categoriaProveedor, marcaProveedor);
        var cambiaOrigen = CambianLosTextosDeClasificacion(textos);

        AsignarTextosDeClasificacion(textos);

        if (cambiaOrigen)
        {
            DejarClasificacionPendiente();
        }
    }

    /// <summary>
    /// Corrige a mano un ítem del catálogo. A diferencia de <see cref="ActualizarPrecio"/>, acá el usuario ve el valor
    /// actual de cada campo, así que un código de barras o una marca vacíos los borran. El código no se edita: es la
    /// clave con que la próxima planilla vuelve a encontrar el ítem. Todo se valida antes de asignar. Si cambia la
    /// descripción, el código de barras o la marca, la clasificación queda pendiente (M-74).
    /// </summary>
    public void Editar(string descripcion, decimal costoReposicion, string? codigoBarras, string? marcaProveedor)
    {
        var datos = NormalizarDatosEditables(descripcion, costoReposicion, codigoBarras);
        var marca = NormalizarTextoDeClasificacion(marcaProveedor, "marca del proveedor");
        var cambiaOrigen = datos.Descripcion != DescripcionProveedor
            || datos.CodigoBarras != CodigoBarras
            || marca != MarcaProveedor;

        DescripcionProveedor = datos.Descripcion;
        CostoReposicion = costoReposicion;
        CodigoBarras = datos.CodigoBarras;
        MarcaProveedor = marca;

        // La fecha de "última planilla" sale de los ítems importados: editar uno a mano no puede adelantarla.
        if (EsCargaManual)
        {
            FechaActualizacion = DateTime.UtcNow;
        }

        if (cambiaOrigen)
        {
            DejarClasificacionPendiente();
        }
    }

    // Un texto nulo conserva el anterior, así que solo cuenta como cambio el que trae un valor distinto.
    private bool CambianLosTextosDeClasificacion((string? Rubro, string? Categoria, string? Marca) textos)
    {
        return (textos.Rubro is not null && textos.Rubro != RubroProveedor)
            || (textos.Categoria is not null && textos.Categoria != CategoriaProveedor)
            || (textos.Marca is not null && textos.Marca != MarcaProveedor);
    }

    // Una sugerencia calculada con datos viejos no se muestra como vigente (M-74): se descarta junto con la fecha.
    private void DejarClasificacionPendiente()
    {
        IdCategoriaSugerida = null;
        IdMarcaSugerida = null;
        FechaClasificacion = null;
    }

    // Reglas comunes al alta (Crear) y a la edición a mano (Editar).
    private static (string Descripcion, string? CodigoBarras) NormalizarDatosEditables(
        string descripcion,
        decimal costoReposicion,
        string? codigoBarras)
    {
        var descripcionNormalizada = (descripcion ?? string.Empty).Trim();
        if (descripcionNormalizada.Length == 0)
        {
            throw new DomainException("La descripción del ítem es obligatoria.");
        }

        if (descripcionNormalizada.Length > LongitudMaximaDescripcion)
        {
            throw new DomainException($"La descripción supera los {LongitudMaximaDescripcion} caracteres.");
        }

        var codigoBarrasNormalizado = string.IsNullOrWhiteSpace(codigoBarras) ? null : codigoBarras.Trim();
        if (codigoBarrasNormalizado is { Length: > LongitudMaximaCodigoBarras })
        {
            throw new DomainException($"El código de barras supera los {LongitudMaximaCodigoBarras} caracteres.");
        }

        if (costoReposicion <= 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(costoReposicion), "El costo de reposición debe ser estrictamente positivo.");
        }

        return (descripcionNormalizada, codigoBarrasNormalizado);
    }

    private static (string? Rubro, string? Categoria, string? Marca) NormalizarTextosDeClasificacion(
        string? rubroProveedor,
        string? categoriaProveedor,
        string? marcaProveedor)
    {
        return (
            NormalizarTextoDeClasificacion(rubroProveedor, "rubro del proveedor"),
            NormalizarTextoDeClasificacion(categoriaProveedor, "categoría del proveedor"),
            NormalizarTextoDeClasificacion(marcaProveedor, "marca del proveedor"));
    }

    private void AsignarTextosDeClasificacion((string? Rubro, string? Categoria, string? Marca) textos)
    {
        RubroProveedor = textos.Rubro ?? RubroProveedor;
        CategoriaProveedor = textos.Categoria ?? CategoriaProveedor;
        MarcaProveedor = textos.Marca ?? MarcaProveedor;
    }

    // Se guarda como lo escribe el proveedor (solo espacios normalizados): la forma de comparación vive en la
    // equivalencia (M-31). Nulo = la planilla no trajo el dato.
    private static string? NormalizarTextoDeClasificacion(string? valor, string nombreCampo)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var normalizado = ReglasTexto.NormalizarEspacios(valor);
        if (normalizado.Length > ReglasClasificacion.LongitudMaximaTextoDeProveedor)
        {
            throw new DomainException(
                $"El {nombreCampo} '{normalizado}' supera los {ReglasClasificacion.LongitudMaximaTextoDeProveedor} caracteres.");
        }

        return normalizado;
    }
}
