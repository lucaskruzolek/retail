using FluentValidation;
using Retail.Application.DTOs.Listas;
using Retail.Application.DTOs.Nube;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Entities;
using Retail.Domain.Exceptions;

namespace Retail.Application.Services;

/// <summary>
/// Importa las listas y los presupuestos pendientes de la nube. Cada uno se guarda con su identificador de origen, que es
/// único en la base: si el aviso a la nube falla o dos terminales importan a la vez, no se duplica.
/// </summary>
public class ImportacionNubeService : IImportacionNubeService
{
    private readonly IBandejaNube _bandeja;
    private readonly IListaService _listaService;
    private readonly IRepository<ListaArticulos> _listaRepository;
    private readonly IRepository<Presupuesto> _presupuestoRepository;
    private readonly IRepository<Articulo> _articuloRepository;
    private readonly IRepository<Cliente> _clienteRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _reloj;

    public ImportacionNubeService(
        IBandejaNube bandeja,
        IListaService listaService,
        IRepository<ListaArticulos> listaRepository,
        IRepository<Presupuesto> presupuestoRepository,
        IRepository<Articulo> articuloRepository,
        IRepository<Cliente> clienteRepository,
        IUnitOfWork unitOfWork,
        TimeProvider reloj)
    {
        _bandeja = bandeja ?? throw new ArgumentNullException(nameof(bandeja));
        _listaService = listaService ?? throw new ArgumentNullException(nameof(listaService));
        _listaRepository = listaRepository ?? throw new ArgumentNullException(nameof(listaRepository));
        _presupuestoRepository = presupuestoRepository ?? throw new ArgumentNullException(nameof(presupuestoRepository));
        _articuloRepository = articuloRepository ?? throw new ArgumentNullException(nameof(articuloRepository));
        _clienteRepository = clienteRepository ?? throw new ArgumentNullException(nameof(clienteRepository));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    public bool EstaConfigurada => _bandeja.EstaConfigurada;

    public async Task<ResultadoImportacionNubeDto> ImportarAsync(int idUsuario, CancellationToken cancellationToken = default)
    {
        if (!_bandeja.EstaConfigurada)
        {
            return new ResultadoImportacionNubeDto();
        }

        var rechazos = new List<string>();
        int listas = 0;
        int presupuestos = 0;
        var fallidos = new List<FalloImportacionNubeDto>();

        foreach (var pendiente in await _bandeja.ObtenerListasAsync(cancellationToken))
        {
            var resultado = await ProcesarAsync(
                $"La lista «{pendiente.Nombre}»",
                () => ImportarListaAsync(pendiente, idUsuario, cancellationToken),
                idLista => _bandeja.MarcarListaImportadaAsync(pendiente.Id, idLista, cancellationToken),
                motivo => _bandeja.RechazarListaAsync(pendiente.Id, motivo, cancellationToken),
                rechazos,
                fallidos);
            listas += resultado == Resultado.Importado ? 1 : 0;
        }

        foreach (var pendiente in await _bandeja.ObtenerPresupuestosAsync(cancellationToken))
        {
            var resultado = await ProcesarAsync(
                $"El presupuesto «{pendiente.Titulo ?? "sin título"}»",
                () => ImportarPresupuestoAsync(pendiente, idUsuario, cancellationToken),
                idPresupuesto => _bandeja.MarcarPresupuestoImportadoAsync(pendiente.Id, idPresupuesto, cancellationToken),
                motivo => _bandeja.RechazarPresupuestoAsync(pendiente.Id, motivo, cancellationToken),
                rechazos,
                fallidos);
            presupuestos += resultado == Resultado.Importado ? 1 : 0;
        }

        return new ResultadoImportacionNubeDto
        {
            ListasImportadas = listas,
            PresupuestosImportados = presupuestos,
            Rechazos = rechazos,
            Fallidos = fallidos
        };
    }

    private enum Resultado
    {
        Importado,
        YaEstaba,
        Rechazado,
        Fallido
    }

    /// <summary>
    /// Importa un pendiente e informa el resultado a la nube. Una regla de negocio incumplida lo rechaza de forma
    /// definitiva; un problema técnico lo deja pendiente y no impide seguir con los demás.
    /// </summary>
    private static async Task<Resultado> ProcesarAsync(
        string descripcion,
        Func<Task<(int Id, bool EsNuevo)>> importar,
        Func<int, Task> marcarImportado,
        Func<string, Task> rechazar,
        List<string> rechazos,
        List<FalloImportacionNubeDto> fallidos)
    {
        var importado = false;
        try
        {
            var (idGenerado, esNuevo) = await importar();
            importado = esNuevo;
            await marcarImportado(idGenerado);
            return esNuevo ? Resultado.Importado : Resultado.YaEstaba;
        }
        catch (Exception ex) when (ex is DomainException or ValidationException)
        {
            await rechazar(ex.Message);
            rechazos.Add($"{descripcion} no se importó: {ex.Message}");
            return Resultado.Rechazado;
        }
        catch (NubeNoDisponibleException) when (importado)
        {
            // Ya está guardado en Retail; la próxima importación lo reconoce y completa el aviso a la nube.
            return Resultado.Importado;
        }
        catch (Exception ex) when (ex is not (NubeNoDisponibleException or OperationCanceledException))
        {
            fallidos.Add(new FalloImportacionNubeDto(descripcion, ex));
            return Resultado.Fallido;
        }
    }

    private async Task<(int Id, bool EsNuevo)> ImportarListaAsync(ListaPendienteDto pendiente, int idUsuario, CancellationToken cancellationToken)
    {
        if (await BuscarListaAsync(pendiente.Id, cancellationToken) is int existente)
        {
            return (existente, false);
        }

        try
        {
            var lista = await _listaService.CrearAsync(
                new CrearListaDto
                {
                    IdUsuario = idUsuario,
                    Nombre = pendiente.Nombre,
                    IdOrigenNube = pendiente.Id,
                    Renglones = pendiente.Renglones
                        .Select(r => new RenglonListaEntradaDto { IdArticulo = r.IdArticulo, Cantidad = r.Cantidad })
                        .ToList()
                },
                cancellationToken);
            return (lista.IdLista, true);
        }
        catch (Exception ex) when (ex is RestriccionDeUnicidadException or DomainException)
        {
            // Otra terminal pudo importarla mientras tanto: en ese caso chocan el identificador o el nombre.
            if (await BuscarListaAsync(pendiente.Id, cancellationToken) is int importada)
            {
                return (importada, false);
            }

            throw;
        }
    }

    private async Task<(int Id, bool EsNuevo)> ImportarPresupuestoAsync(PresupuestoPendienteDto pendiente, int idUsuario, CancellationToken cancellationToken)
    {
        if (await BuscarPresupuestoAsync(pendiente.Id, cancellationToken) is int existente)
        {
            return (existente, false);
        }

        try
        {
            await ExigirReferenciasAsync(pendiente, cancellationToken);

            var emisionLocal = TimeZoneInfo.ConvertTimeFromUtc(pendiente.FechaEmisionUtc, _reloj.LocalTimeZone);
            var presupuesto = Presupuesto.Importar(
                pendiente.Id,
                idUsuario,
                pendiente.IdCliente,
                pendiente.Titulo,
                pendiente.Renglones.Select(r => new RenglonAPresupuestar(r.IdArticulo, r.Descripcion, r.Cantidad, r.PrecioUnitario)).ToList(),
                pendiente.FechaEmisionUtc,
                DateOnly.FromDateTime(emisionLocal),
                pendiente.FechaVencimiento);

            if (presupuesto.Total != pendiente.Total)
            {
                throw new DomainException($"El total cotizado ({pendiente.Total:C}) no coincide con la suma de sus renglones ({presupuesto.Total:C}).");
            }

            await _presupuestoRepository.AddAsync(presupuesto, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return (presupuesto.Id, true);
        }
        catch (RestriccionDeUnicidadException)
        {
            _unitOfWork.DescartarCambios();
            if (await BuscarPresupuestoAsync(pendiente.Id, cancellationToken) is int importado)
            {
                return (importado, false);
            }

            throw;
        }
        finally
        {
            _unitOfWork.DescartarCambios();
        }
    }

    /// <summary>
    /// El artículo puede haberse dado de baja después de cotizar (el Punto de venta ya lo contempla al recuperarlo), pero
    /// tiene que existir. El cliente debe seguir activo, igual que al emitir.
    /// </summary>
    private async Task ExigirReferenciasAsync(PresupuestoPendienteDto pendiente, CancellationToken cancellationToken)
    {
        var ids = pendiente.Renglones.Select(r => r.IdArticulo).Distinct().ToList();
        var articulos = await _articuloRepository.FindAsync(a => ids.Contains(a.Id), includeDeleted: true, cancellationToken);
        var faltante = pendiente.Renglones.FirstOrDefault(r => articulos.All(a => a.Id != r.IdArticulo));
        if (faltante is not null)
        {
            throw new DomainException($"El artículo «{faltante.Descripcion}» no existe en Retail.");
        }

        if (pendiente.IdCliente is int idCliente
            && await _clienteRepository.GetByIdAsync(idCliente, includeDeleted: false, cancellationToken) is null)
        {
            throw new DomainException($"No se encontró ningún cliente activo con el identificador {idCliente}.");
        }
    }

    private async Task<int?> BuscarListaAsync(Guid idOrigen, CancellationToken cancellationToken)
    {
        var encontradas = await _listaRepository.FindAsync(l => l.IdOrigenNube == idOrigen, includeDeleted: true, cancellationToken);
        return encontradas.Count == 0 ? null : encontradas[0].Id;
    }

    private async Task<int?> BuscarPresupuestoAsync(Guid idOrigen, CancellationToken cancellationToken)
    {
        var encontrados = await _presupuestoRepository.FindAsync(p => p.IdOrigenNube == idOrigen, includeDeleted: true, cancellationToken);
        return encontrados.Count == 0 ? null : encontrados[0].Id;
    }
}
