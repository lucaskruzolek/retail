using FluentValidation;
using Retail.Application.DTOs.Clientes;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Common;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.Application.Services;

/// <summary>
/// Implementación de los casos de uso para la administración del padrón de clientes y cuentas corrientes comerciales (RF-20).
/// </summary>
public class ClienteService : IClienteService
{
    private readonly IRepository<Cliente> _clienteRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IValidator<CrearClienteDto> _crearClienteValidator;
    private readonly IValidator<ActualizarClienteDto> _actualizarClienteValidator;
    private readonly IValidator<RegistrarCobranzaDto> _registrarCobranzaValidator;
    private readonly ICajaService _cajaService;
    private readonly ITicketPrinterService _ticketPrinterService;
    private readonly IClienteQueryService? _clienteQueryService;

    public ClienteService(
        IRepository<Cliente> clienteRepository,
        IUnitOfWork unitOfWork,
        IValidator<CrearClienteDto> crearClienteValidator,
        IValidator<ActualizarClienteDto> actualizarClienteValidator,
        IValidator<RegistrarCobranzaDto> registrarCobranzaValidator,
        ICajaService cajaService,
        ITicketPrinterService ticketPrinterService,
        IClienteQueryService? clienteQueryService = null)
    {
        _clienteRepository = clienteRepository ?? throw new ArgumentNullException(nameof(clienteRepository));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _crearClienteValidator = crearClienteValidator ?? throw new ArgumentNullException(nameof(crearClienteValidator));
        _actualizarClienteValidator = actualizarClienteValidator ?? throw new ArgumentNullException(nameof(actualizarClienteValidator));
        _registrarCobranzaValidator = registrarCobranzaValidator ?? throw new ArgumentNullException(nameof(registrarCobranzaValidator));
        _cajaService = cajaService ?? throw new ArgumentNullException(nameof(cajaService));
        _ticketPrinterService = ticketPrinterService ?? throw new ArgumentNullException(nameof(ticketPrinterService));
        _clienteQueryService = clienteQueryService;
    }

    public async Task<ClientesPaginadosDto> ListarClientesPaginadosAsync(ConsultaClientesDto consulta, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consulta);

        if (_clienteQueryService != null)
        {
            return await _clienteQueryService.ObtenerClientesPaginadosAsync(consulta, cancellationToken);
        }

        var todos = await BuscarClientesAsync(string.Empty, cancellationToken);
        var query = todos.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(consulta.TerminoBusqueda))
        {
            var term = consulta.TerminoBusqueda.Trim();
            query = query.Where(c =>
                ReglasBusqueda.Coincide(term, c.RazonSocialONombre) ||
                ReglasBusqueda.Contiene(c.NumeroDocumento, term) ||
                ReglasBusqueda.Contiene(c.Email, term));
        }

        if (consulta.CondicionIva.HasValue)
        {
            query = query.Where(c => c.CondicionIva == consulta.CondicionIva.Value);
        }

        bool conDeuda = consulta.EstadosDeuda.Contains(FiltroDeudaClienteEnum.ConDeuda);
        bool sinDeuda = consulta.EstadosDeuda.Contains(FiltroDeudaClienteEnum.SinDeuda);
        if (conDeuda != sinDeuda)
        {
            query = query.Where(c => (c.SaldoCuentaCorriente > 0m) == conDeuda);
        }

        bool conCuentaCorriente = consulta.EstadosCuentaCorriente.Contains(FiltroCuentaCorrienteClienteEnum.ConCuentaCorriente);
        bool sinCuentaCorriente = consulta.EstadosCuentaCorriente.Contains(FiltroCuentaCorrienteClienteEnum.SinCuentaCorriente);
        if (conCuentaCorriente != sinCuentaCorriente)
        {
            query = query.Where(c => c.TieneCuentaCorriente == conCuentaCorriente);
        }

        var filtrados = query
            .OrderBy(c => ReglasBusqueda.Relevancia(c.RazonSocialONombre, consulta.TerminoBusqueda))
            .ThenBy(c => c.RazonSocialONombre)
            .ToList();
        int tamano = Math.Max(1, consulta.TamanoPagina);
        int pagina = Math.Max(1, consulta.Pagina);
        var items = filtrados.Skip((pagina - 1) * tamano).Take(tamano).ToList();

        return new ClientesPaginadosDto
        {
            Items = items,
            TotalRegistros = filtrados.Count,
            TotalClientes = todos.Count,
            TotalClientesConDeuda = todos.Count(c => c.SaldoCuentaCorriente > 0m),
            TotalDeudaCartera = todos.Sum(c => c.SaldoCuentaCorriente),
            PaginaActual = pagina,
            TamanoPagina = tamano
        };
    }

    public async Task<IReadOnlyList<ClienteDto>> BuscarClientesAsync(string terminoBusqueda, CancellationToken cancellationToken = default)
    {
        if (_clienteQueryService != null)
        {
            return await _clienteQueryService.BuscarClientesRapidoAsync(terminoBusqueda, 50, cancellationToken);
        }

        var todos = await _clienteRepository.ListAllAsync(includeDeleted: false, cancellationToken);

        if (string.IsNullOrWhiteSpace(terminoBusqueda))
        {
            return todos
                .OrderBy(c => c.RazonSocialONombre)
                .Select(MapToDto)
                .ToList();
        }

        string termino = terminoBusqueda.Trim();

        return todos
            .Where(c => ReglasBusqueda.Coincide(termino, c.RazonSocialONombre) ||
                        ReglasBusqueda.Contiene(c.NumeroDocumento, termino) ||
                        ReglasBusqueda.Contiene(c.Email, termino))
            .OrderBy(c => ReglasBusqueda.Relevancia(c.RazonSocialONombre, termino))
            .ThenBy(c => c.RazonSocialONombre)
            .Select(MapToDto)
            .ToList();
    }

    public async Task<ClienteDto?> ObtenerClientePorIdAsync(int idCliente, CancellationToken cancellationToken = default)
    {
        var cliente = await _clienteRepository.GetByIdAsync(idCliente, cancellationToken);
        return cliente == null || cliente.IsDeleted ? null : MapToDto(cliente);
    }

    public async Task<ClienteDto> CrearClienteAsync(CrearClienteDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        await _crearClienteValidator.ValidateAndThrowAsync(dto, cancellationToken);

        // Se compara la forma canónica: "12.345.678" y "12345678" son el mismo DNI (C-1). El documento es opcional:
        // sin documento no hay nada que comparar, y varios clientes pueden no tenerlo.
        string? documentoNormalizado = NormalizarDocumentoOpcional(dto.TipoDocumento, dto.NumeroDocumento);

        if (documentoNormalizado is not null)
        {
            var existente = await _clienteRepository.FindAsync(c => c.NumeroDocumento == documentoNormalizado, cancellationToken);
            if (existente.Count > 0)
            {
                throw new InvalidOperationException($"Ya existe un cliente activo registrado con el número de documento '{documentoNormalizado}'.");
            }
        }

        var cliente = Cliente.Crear(
            dto.RazonSocialONombre,
            dto.TipoDocumento,
            dto.NumeroDocumento,
            dto.CondicionIva,
            dto.DomicilioFiscal,
            dto.Telefono,
            dto.Email);

        if (dto.TieneCuentaCorriente)
        {
            cliente.HabilitarCuentaCorriente(dto.LimiteCredito, dto.SinLimiteCredito);
        }

        await _clienteRepository.AddAsync(cliente, cancellationToken);
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (RestriccionDeUnicidadException ex)
        {
            // Otra terminal dio de alta el mismo documento entre la comprobación y el guardado: el índice único es la
            // garantía final.
            throw new InvalidOperationException($"Ya existe un cliente activo registrado con el número de documento '{documentoNormalizado}'.", ex);
        }

        return MapToDto(cliente);
    }

    public async Task ActualizarClienteAsync(ActualizarClienteDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        await _actualizarClienteValidator.ValidateAndThrowAsync(dto, cancellationToken);

        var cliente = await _clienteRepository.GetByIdAsync(dto.IdCliente, cancellationToken)
            ?? throw new KeyNotFoundException($"No se encontró el cliente activo con ID {dto.IdCliente}.");

        string? documentoNormalizado = NormalizarDocumentoOpcional(dto.TipoDocumento, dto.NumeroDocumento);

        if (documentoNormalizado is not null)
        {
            var duplicado = await _clienteRepository.FindAsync(
                c => c.NumeroDocumento == documentoNormalizado && c.Id != dto.IdCliente,
                cancellationToken);

            if (duplicado.Count > 0)
            {
                throw new InvalidOperationException($"Ya existe otro cliente activo registrado con el número de documento '{documentoNormalizado}'.");
            }
        }

        try
        {
            cliente.ActualizarDatos(
                dto.RazonSocialONombre,
                dto.TipoDocumento,
                dto.NumeroDocumento,
                dto.CondicionIva,
                dto.DomicilioFiscal,
                dto.Telefono,
                dto.Email);

            if (dto.TieneCuentaCorriente)
            {
                if (!cliente.TieneCuentaCorriente)
                {
                    cliente.HabilitarCuentaCorriente(dto.LimiteCredito, dto.SinLimiteCredito);
                }
                else
                {
                    cliente.ModificarLimiteCredito(dto.LimiteCredito, dto.SinLimiteCredito);
                }
            }
            else if (cliente.TieneCuentaCorriente)
            {
                cliente.DeshabilitarCuentaCorriente();
            }
        }
        catch
        {
            // El Dominio puede rechazar la cuenta corriente (por ejemplo, un límite menor a la deuda) después de que
            // ActualizarDatos ya modificó el cliente: se descarta para que no se guarde con la próxima operación.
            _unitOfWork.DescartarCambios();
            throw;
        }

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (RestriccionDeUnicidadException ex)
        {
            throw new InvalidOperationException($"Ya existe otro cliente activo registrado con el número de documento '{documentoNormalizado}'.", ex);
        }
        catch (ConflictoDeConcurrenciaException ex)
        {
            // El rowversion del cliente detecta, por ejemplo, una venta a crédito registrada en otra terminal
            // mientras se editaba el límite (H2).
            throw new ConflictoDeConcurrenciaException(
                "Otro usuario modificó este cliente (por ejemplo, registró una venta a crédito) mientras lo editaba. Vuelva a abrirlo para ver los datos actualizados.",
                ex);
        }
    }

    public async Task BajaClienteAsync(int idCliente, CancellationToken cancellationToken = default)
    {
        var cliente = await _clienteRepository.GetByIdAsync(idCliente, cancellationToken)
            ?? throw new KeyNotFoundException($"No se encontró el cliente activo con ID {idCliente}.");

        cliente.MarkAsDeleted();
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task DebitarCuentaCorrienteAsync(int idCliente, decimal monto, CancellationToken cancellationToken = default)
    {
        var cliente = await _clienteRepository.GetByIdAsync(idCliente, cancellationToken)
            ?? throw new KeyNotFoundException($"No se encontró el cliente activo con ID {idCliente}.");

        cliente.DebitarCuentaCorriente(monto);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CobranzaHistorialDto>> ListarHistorialCobranzasAsync(int idCliente, CancellationToken cancellationToken = default)
    {
        var cliente = await _clienteRepository.GetByIdWithIncludesAsync(idCliente, cancellationToken, c => c.Cobranzas);
        if (cliente == null)
        {
            return Array.Empty<CobranzaHistorialDto>();
        }

        return cliente.Cobranzas
            .OrderByDescending(c => c.FechaHora)
            .Select(c => new CobranzaHistorialDto
            {
                IdCobranza = c.Id,
                IdCliente = c.IdCliente,
                IdTurno = c.IdTurno,
                IdUsuario = c.IdUsuario,
                UsuarioNombre = null,
                FechaHora = c.FechaHora,
                MedioPago = c.MedioPago,
                Monto = c.Monto,
                Referencia = c.Referencia
            })
            .ToList();
    }

    public async Task<CobranzaResultadoDto> RegistrarCobranzaAsync(RegistrarCobranzaDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        await _registrarCobranzaValidator.ValidateAndThrowAsync(dto, cancellationToken);

        var turnoActivo = await _cajaService.ObtenerTurnoActivoAsync(cancellationToken);
        if (turnoActivo == null || turnoActivo.Estado != Retail.Domain.Enums.EstadoTurnoEnum.Abierto)
        {
            throw new InvalidOperationException("No se puede registrar una cobranza sin un turno de caja activo y abierto.");
        }

        if (turnoActivo.IdTurno != dto.IdTurno)
        {
            throw new InvalidOperationException($"El turno especificado (#{dto.IdTurno}) no coincide con el turno activo actual (#{turnoActivo.IdTurno}).");
        }

        // Solo el dueño del turno cobra sobre él (MT-14).
        if (turnoActivo.IdUsuario != dto.IdUsuario)
        {
            throw new TurnoAjenoException(MensajesDeTurno.TurnoAjeno(turnoActivo.NombreUsuario));
        }

        var cliente = await _clienteRepository.GetByIdWithIncludesAsync(dto.IdCliente, cancellationToken, c => c.Cobranzas)
            ?? throw new KeyNotFoundException($"No se encontró el cliente activo con ID {dto.IdCliente}.");

        decimal saldoAnterior = cliente.SaldoCuentaCorriente;

        var cobranza = cliente.RegistrarCobranza(
            dto.IdTurno,
            dto.IdUsuario,
            dto.Monto,
            dto.MedioPago,
            dto.Referencia);

        try
        {
            await _cajaService.RegistrarIngresoCobranzaAsync(dto.IdTurno, dto.Monto, dto.MedioPago, cancellationToken);
        }
        catch (ConflictoDeConcurrenciaException ex)
        {
            // El guardado único falló porque el cliente o el turno cambiaron en otra terminal. CajaService ya
            // convirtió en CajaCerradaException el caso del turno cerrado (que pasa por el catch genérico).
            _unitOfWork.DescartarCambios();
            throw new ConflictoDeConcurrenciaException(
                "La cuenta del cliente cambió en otra terminal mientras se registraba la cobranza. Vuelva a intentarlo.",
                ex);
        }
        catch
        {
            // La cobranza ya redujo la deuda del cliente: si la caja la rechaza (por ejemplo, porque otra terminal
            // cerró el turno), se descarta para que no se guarde con la próxima operación.
            _unitOfWork.DescartarCambios();
            throw;
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var resultado = new CobranzaResultadoDto
        {
            IdCobranza = cobranza.Id,
            IdCliente = cliente.Id,
            ClienteNombre = cliente.RazonSocialONombre,
            FechaHora = cobranza.FechaHora,
            MedioPago = cobranza.MedioPago,
            MontoAbonado = cobranza.Monto,
            SaldoAnterior = saldoAnterior,
            NuevoSaldo = cliente.SaldoCuentaCorriente,
            Referencia = cobranza.Referencia
        };

        try
        {
            await _ticketPrinterService.ImprimirReciboCobranzaAsync(resultado, cancellationToken);
        }
        catch
        {
            // La eventual falla de hardware de impresión no cancela la transacción financiera ya confirmada.
        }

        return resultado;
    }

    private static string? NormalizarDocumentoOpcional(TipoDocumentoEnum tipo, string? numero)
    {
        return string.IsNullOrWhiteSpace(numero) ? null : ReglasDocumento.Normalizar(tipo, numero);
    }

    private static ClienteDto MapToDto(Cliente c) => new()
    {
        IdCliente = c.Id,
        RazonSocialONombre = c.RazonSocialONombre,
        TipoDocumento = c.TipoDocumento,
        NumeroDocumento = c.NumeroDocumento,
        CondicionIva = c.CondicionIva,
        DomicilioFiscal = c.DomicilioFiscal,
        Telefono = c.Telefono,
        Email = c.Email,
        TieneCuentaCorriente = c.TieneCuentaCorriente,
        LimiteCredito = c.LimiteCredito,
        SinLimiteCredito = c.SinLimiteCredito,
        SaldoCuentaCorriente = c.SaldoCuentaCorriente
    };
}
