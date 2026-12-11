namespace Retail.Application.DTOs.Actualizaciones;

/// <summary>
/// Los bytes exactos del manifiesto y su firma. Se mantienen sin interpretar: la firma se verifica sobre esos bytes,
/// antes de deserializarlos.
/// </summary>
public sealed record ManifiestoFirmadoDto(byte[] Contenido, byte[] Firma);
