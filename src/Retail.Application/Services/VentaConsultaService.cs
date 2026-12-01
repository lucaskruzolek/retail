using Retail.Application.DTOs.Ventas;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Entities;

namespace Retail.Application.Services;

/// <summary>
/// Listado de ventas con el alcance por rol de la pantalla Ventas (VF-13). La regla vive en Aplicación y no solo en la
/// vista: el servicio es el que decide qué ve cada actor.
/// </summary>
public class VentaConsultaService : IVentaConsultaService
{
    private readonly IVentaQueryService _consultas;
    private readonly IRepository<Usuario> _usuarios;
    private readonly ITurnoQueryService _turnos;
    private readonly ITerminalLocal _terminalLocal;

    public VentaConsultaService(
        IVentaQueryService consultas,
        IRepository<Usuario> usuarios,
        ITurnoQueryService turnos,
        ITerminalLocal terminalLocal)
    {
        _consultas = consultas ?? throw new ArgumentNullException(nameof(consultas));
        _usuarios = usuarios ?? throw new ArgumentNullException(nameof(usuarios));
        _turnos = turnos ?? throw new ArgumentNullException(nameof(turnos));
        _terminalLocal = terminalLocal ?? throw new ArgumentNullException(nameof(terminalLocal));
    }

    public async Task<VentasPaginadasDto> ListarAsync(
        int idActor,
        ConsultaVentasDto consulta,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consulta);

        var actor = await AutorizacionGerente.ExigirActivoAsync(_usuarios, idActor, cancellationToken);
        if (actor.EsGerente())
        {
            return await _consultas.ListarAsync(consulta, cancellationToken);
        }

        // Cualquier otro rol ve solo el turno abierto de esta terminal; sin turno abierto, no ve nada.
        var turno = _terminalLocal.IdTerminal is int idTerminal
            ? await _turnos.ObtenerAbiertoDeTerminalAsync(idTerminal, cancellationToken)
            : null;

        if (turno is null)
        {
            return new VentasPaginadasDto
            {
                Pagina = consulta.Pagina,
                TamanoPagina = consulta.TamanoPagina
            };
        }

        return await _consultas.ListarAsync(
            consulta with { IdTurno = turno.IdTurno, Desde = null, Hasta = null },
            cancellationToken);
    }
}
