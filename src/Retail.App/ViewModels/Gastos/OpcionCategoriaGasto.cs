using Retail.Domain.Enums;

namespace Retail.App.ViewModels.Gastos;

/// <summary>
/// Opción de un combo de categorías de gasto: <see cref="Valor"/> en <c>null</c> es "Todas" (filtro de la lista) y no se
/// usa en el formulario.
/// </summary>
public sealed record OpcionCategoriaGasto(CategoriaGastoEnum? Valor, string Texto);
