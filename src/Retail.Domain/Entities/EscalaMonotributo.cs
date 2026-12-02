using Retail.Domain.Common;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;

namespace Retail.Domain.Entities;

/// <summary>
/// Escala de categorías del monotributo vigente desde una fecha (Módulo 5.7, MM-02). Es una raíz de agregado con sus
/// once <see cref="CategoriaMonotributo"/> internas: la invariante "los topes crecen de A a K" involucra a todas las
/// categorías a la vez, y solo la raíz puede custodiarla de forma atómica. Los valores viven en la base y no en el código
/// (MM-03) porque ARCA los actualiza dos veces por año; cada actualización es una escala nueva (MM-04).
/// </summary>
public class EscalaMonotributo : BaseEntity, IAggregateRoot
{
    /// <summary>Primera letra de la escala.</summary>
    public const char LetraPrimera = 'A';

    /// <summary>Última letra de la escala: la categoría máxima.</summary>
    public const char LetraUltima = 'K';

    /// <summary>Cantidad de categorías que tiene toda escala (A a K).</summary>
    public const int CantidadCategorias = 11;

    /// <summary>Largo máximo de la fuente (URL y fecha de consulta) que documenta de dónde salieron los valores.</summary>
    public const int LongitudMaximaFuente = 500;

    private readonly List<CategoriaMonotributo> _categorias = new();

    /// <summary>Fecha desde la que rige la escala. Se fija al crearla y no cambia.</summary>
    public DateOnly VigenteDesde { get; private set; }

    /// <summary>Origen de los valores: la URL oficial y la fecha de consulta.</summary>
    public string Fuente { get; private set; } = string.Empty;

    /// <summary>Precio unitario máximo de una cosa mueble para permanecer en el régimen (MM-13).</summary>
    public decimal PrecioUnitarioMaximo { get; private set; }

    /// <summary>
    /// Porcentaje del tope de la categoría máxima que, alcanzado por las compras de 12 meses, es causal de exclusión
    /// (MM-14). Es <c>null</c> si el control de compras no se usa.
    /// </summary>
    public decimal? PorcentajeComprasExclusion { get; private set; }

    /// <summary>Las once categorías, ordenadas por letra de A a K.</summary>
    public IReadOnlyList<CategoriaMonotributo> Categorias => _categorias.OrderBy(c => c.Letra).ToList().AsReadOnly();

    /// <summary>La categoría máxima (K): su tope de ingresos define la exclusión del régimen.</summary>
    public CategoriaMonotributo CategoriaMaxima => ObtenerCategoria(LetraUltima);

    protected EscalaMonotributo() { }

    /// <summary>Crea una escala validando todas sus invariantes.</summary>
    /// <exception cref="DomainException">Algún dato incumple una invariante de la escala.</exception>
    public static EscalaMonotributo Crear(
        DateOnly vigenteDesde,
        string fuente,
        decimal precioUnitarioMaximo,
        decimal? porcentajeComprasExclusion,
        IEnumerable<ValoresCategoriaMonotributo> categorias)
    {
        ArgumentNullException.ThrowIfNull(categorias);

        var valores = categorias.ToList();
        var fuenteNormalizada = ValidarDatos(fuente, precioUnitarioMaximo, porcentajeComprasExclusion, valores);

        var escala = new EscalaMonotributo
        {
            VigenteDesde = vigenteDesde,
            Fuente = fuenteNormalizada,
            PrecioUnitarioMaximo = precioUnitarioMaximo,
            PorcentajeComprasExclusion = porcentajeComprasExclusion
        };

        escala._categorias.AddRange(valores.OrderBy(v => v.Letra).Select(v => new CategoriaMonotributo(v)));
        return escala;
    }

    /// <summary>
    /// Reemplaza los valores de la escala, salvo su fecha de vigencia. Valida todo antes de asignar y conserva las
    /// categorías existentes, para que su identidad no cambie.
    /// </summary>
    /// <exception cref="DomainException">Algún dato incumple una invariante de la escala.</exception>
    public void ActualizarValores(
        string fuente,
        decimal precioUnitarioMaximo,
        decimal? porcentajeComprasExclusion,
        IEnumerable<ValoresCategoriaMonotributo> categorias)
    {
        ArgumentNullException.ThrowIfNull(categorias);

        var valores = categorias.ToList();
        var fuenteNormalizada = ValidarDatos(fuente, precioUnitarioMaximo, porcentajeComprasExclusion, valores);

        Fuente = fuenteNormalizada;
        PrecioUnitarioMaximo = precioUnitarioMaximo;
        PorcentajeComprasExclusion = porcentajeComprasExclusion;

        foreach (var valor in valores)
        {
            ObtenerCategoria(valor.Letra).AsignarValores(valor);
        }
    }

    /// <summary>Devuelve la categoría de esa letra.</summary>
    /// <exception cref="DomainException">La escala no tiene esa letra.</exception>
    public CategoriaMonotributo ObtenerCategoria(char letra)
    {
        return _categorias.FirstOrDefault(c => c.Letra == letra)
            ?? throw new DomainException($"La escala no tiene la categoría '{letra}'.");
    }

    /// <summary>Indica si la letra es una categoría válida del monotributo (A a K).</summary>
    public static bool EsLetraValida(char letra)
    {
        return letra is >= LetraPrimera and <= LetraUltima;
    }

    private static string ValidarDatos(
        string? fuente,
        decimal precioUnitarioMaximo,
        decimal? porcentajeComprasExclusion,
        List<ValoresCategoriaMonotributo> categorias)
    {
        var fuenteNormalizada = fuente?.Trim() ?? string.Empty;
        if (fuenteNormalizada.Length == 0)
        {
            throw new DomainException("La fuente de la escala del monotributo es obligatoria.");
        }

        if (fuenteNormalizada.Length > LongitudMaximaFuente)
        {
            throw new DomainException($"La fuente de la escala no puede superar los {LongitudMaximaFuente} caracteres.");
        }

        if (precioUnitarioMaximo <= 0m)
        {
            throw new DomainException("El precio unitario máximo debe ser mayor que cero.");
        }

        if (porcentajeComprasExclusion is < 1m or > 100m)
        {
            throw new DomainException("El porcentaje de compras para la exclusión debe estar entre 1 y 100.");
        }

        ValidarCategorias(categorias);
        return fuenteNormalizada;
    }

    private static void ValidarCategorias(List<ValoresCategoriaMonotributo> categorias)
    {
        if (categorias.Count != CantidadCategorias)
        {
            throw new DomainException($"La escala debe tener exactamente {CantidadCategorias} categorías (A a K).");
        }

        var ordenadas = categorias.OrderBy(c => c.Letra).ToList();
        for (var i = 0; i < CantidadCategorias; i++)
        {
            var esperada = (char)(LetraPrimera + i);
            if (ordenadas[i].Letra != esperada)
            {
                throw new DomainException(
                    "Las categorías de la escala deben ser las letras de A a K, sin repetir ninguna.");
            }
        }

        if (ordenadas.Any(c => c.TopeIngresos <= 0m || c.SuperficieM2 <= 0m || c.EnergiaKwh <= 0m || c.Alquileres <= 0m))
        {
            throw new DomainException("Todos los valores de las categorías deben ser mayores que cero.");
        }

        for (var i = 1; i < CantidadCategorias; i++)
        {
            var anterior = ordenadas[i - 1];
            var actual = ordenadas[i];

            ExigirNoDecreciente(actual.TopeIngresos, anterior.TopeIngresos, "tope de ingresos", actual.Letra);
            ExigirNoDecreciente(actual.SuperficieM2, anterior.SuperficieM2, "superficie", actual.Letra);
            ExigirNoDecreciente(actual.EnergiaKwh, anterior.EnergiaKwh, "energía", actual.Letra);
            ExigirNoDecreciente(actual.Alquileres, anterior.Alquileres, "alquileres", actual.Letra);
        }
    }

    private static void ExigirNoDecreciente(decimal actual, decimal anterior, string parametro, char letra)
    {
        if (actual < anterior)
        {
            throw new DomainException(
                $"El {parametro} de la categoría {letra} no puede ser menor que el de la categoría anterior.");
        }
    }
}
