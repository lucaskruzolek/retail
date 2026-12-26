namespace Retail.Application.DTOs.Nube;

/// <summary>Lista creada en la nube que todavía no se importó a Retail.</summary>
public record class ListaPendienteDto(Guid Id, string Nombre, IReadOnlyList<RenglonListaPendienteDto> Renglones);

public record class RenglonListaPendienteDto(int IdArticulo, int Cantidad);
