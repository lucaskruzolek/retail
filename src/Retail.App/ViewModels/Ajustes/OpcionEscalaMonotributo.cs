namespace Retail.App.ViewModels.Ajustes;

/// <summary>Una escala del historial tal como la muestra el selector de Ajustes.</summary>
/// <param name="Id">Identificador de la escala.</param>
/// <param name="Texto">Fecha de vigencia, con la marca "(vigente)" si es la que rige hoy.</param>
public sealed record OpcionEscalaMonotributo(int Id, string Texto);
