using Retail.Domain.Common;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.Domain.Entities;

/// <summary>
/// Raíz de Agregado que representa un gasto del negocio (luz, alquiler, tinta, reparaciones). A diferencia de
/// <see cref="Compra"/>, no mueve stock ni costos: solo resta en el resultado del período (G-1). Es un registro plano,
/// sin renglones (G-2). El tipo de comprobante reutiliza los de la compra porque decide lo mismo: una FACTURA suma en
/// el control de exclusión del monotributo y un REMITO no (G-4, G-8).
/// </summary>
public class Gasto : BaseEntity, IAggregateRoot
{
    public const int LongitudMaximaDescripcion = 200;

    private Gasto() { }

    public DateTime FechaEmision { get; private set; }

    public decimal Monto { get; private set; }

    public CategoriaGastoEnum Categoria { get; private set; }

    public string Descripcion { get; private set; } = string.Empty;

    /// <summary>Proveedor al que se le pagó; opcional (G-5).</summary>
    public int? IdProveedor { get; private set; }

    public Proveedor? Proveedor { get; private set; }

    public int IdUsuario { get; private set; }

    public Usuario? Usuario { get; private set; }

    /// <summary><see cref="Compra.TipoFactura"/> o <see cref="Compra.TipoRemito"/>.</summary>
    public string TipoComprobante { get; private set; } = string.Empty;

    /// <summary>Obligatorio en una factura; en un remito puede quedar vacío (un remito de feria puede no tenerlo).</summary>
    public string NumeroComprobante { get; private set; } = string.Empty;

    /// <summary>Único punto de instanciación del agregado.</summary>
    public static Gasto Registrar(
        int idUsuario,
        DateTime fechaEmision,
        decimal monto,
        CategoriaGastoEnum categoria,
        string descripcion,
        string tipoComprobante,
        string? numeroComprobante,
        int? idProveedor = null)
    {
        if (idUsuario <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(idUsuario), "El identificador de usuario debe ser mayor a cero.");
        }

        var gasto = new Gasto { IdUsuario = idUsuario };
        gasto.Corregir(fechaEmision, monto, categoria, descripcion, tipoComprobante, numeroComprobante, idProveedor);
        return gasto;
    }

    /// <summary>
    /// Corrige los datos del gasto con las mismas invariantes que <see cref="Registrar"/>. Si alguna falla, el gasto
    /// queda como estaba.
    /// </summary>
    public void Corregir(
        DateTime fechaEmision,
        decimal monto,
        CategoriaGastoEnum categoria,
        string descripcion,
        string tipoComprobante,
        string? numeroComprobante,
        int? idProveedor = null)
    {
        if (monto <= 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(monto), "El monto debe ser mayor a cero.");
        }

        if (!Enum.IsDefined(categoria))
        {
            throw new DomainException("La categoría del gasto no es válida.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(descripcion);
        var descripcionRecortada = descripcion.Trim();
        if (descripcionRecortada.Length > LongitudMaximaDescripcion)
        {
            throw new DomainException($"La descripción no puede superar los {LongitudMaximaDescripcion} caracteres.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(tipoComprobante);
        var tipoRecortado = tipoComprobante.Trim();
        if (tipoRecortado != Compra.TipoFactura && tipoRecortado != Compra.TipoRemito)
        {
            throw new DomainException("El tipo de comprobante debe ser FACTURA o REMITO.");
        }

        var numeroRecortado = numeroComprobante?.Trim() ?? string.Empty;
        if (tipoRecortado == Compra.TipoFactura && numeroRecortado.Length == 0)
        {
            throw new DomainException("Una factura debe tener número de comprobante.");
        }

        if (fechaEmision > DateTime.UtcNow.AddDays(1))
        {
            throw new DomainException("La fecha de emisión no puede ser una fecha futura.");
        }

        if (idProveedor.HasValue && idProveedor.Value <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(idProveedor), "El identificador de proveedor debe ser mayor a cero.");
        }

        FechaEmision = fechaEmision;
        Monto = ReglasMonetarias.Redondear(monto);
        Categoria = categoria;
        Descripcion = descripcionRecortada;
        TipoComprobante = tipoRecortado;
        NumeroComprobante = numeroRecortado;
        IdProveedor = idProveedor;
    }
}
