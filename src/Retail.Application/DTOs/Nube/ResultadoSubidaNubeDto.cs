namespace Retail.Application.DTOs.Nube;

/// <summary>Resultado de actualizar la copia de la base en la nube.</summary>
/// <param name="FilasSubidas">Filas nuevas o modificadas que se enviaron.</param>
/// <param name="FilasBorradas">Filas que ya no existen en la base local y se quitaron de la copia.</param>
/// <param name="TablasConError">Tablas que no se pudieron actualizar; las demás quedaron al día.</param>
public record class ResultadoSubidaNubeDto(int FilasSubidas, int FilasBorradas, IReadOnlyList<string> TablasConError);
