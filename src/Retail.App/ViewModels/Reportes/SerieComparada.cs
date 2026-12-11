namespace Retail.App.ViewModels.Reportes;

/// <summary>
/// Una serie de importes por período para <see cref="ConstructorGraficos.ComparacionPorPeriodo"/>. La posición en la
/// lista decide el color: la primera va en carmín y las demás en el gris de contexto.
/// </summary>
/// <param name="Nombre">Nombre que muestra el tooltip.</param>
/// <param name="Valores">Un valor por etiqueta del eje horizontal.</param>
public sealed record SerieComparada(string Nombre, IReadOnlyList<decimal> Valores);
