using FluentValidation;
using Retail.Application.DTOs.Articulos;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.DTOs.Presupuestos;
using Retail.Application.DTOs.Ventas;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Common;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;

namespace Retail.Application.Services;

/// <summary>
/// Implementación de los casos de uso del Punto de Venta (POS) y orquestación de ventas en mostrador (RF-09, RF-10, RNF-01).
/// Provee consultas directas al motor relacional sin tracking y orquesta la interacción con comprobantes térmicos.
/// </summary>
public class VentaService : IVentaService
{
    private readonly IRepository<Articulo> _articuloRepository;
    private readonly IArticuloQueryService _articuloQueryService;
    private readonly IRepository<Venta> _ventaRepository;
    private readonly IRepository<TurnoCaja> _turnoRepository;
    private readonly IRepository<Cliente> _clienteRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IValidator<CrearVentaDto> _crearVentaValidator;
    private readonly ITicketPrinterService _ticketPrinterService;
    private readonly IRepository<Presupuesto> _presupuestoRepository;
    private readonly IPresupuestoQueryService _presupuestoQueryService;
    private readonly IRepository<ConfiguracionComercial> _configuracionRepository;
    private readonly IRepository<Terminal> _terminalRepository;
    private readonly IRepository<ComprobanteFiscal> _comprobanteRepository;
    private readonly IFiscalService _fiscalService;
    private readonly PresupuestoEmisionFiscal _presupuestoEmision;
    private readonly TimeProvider _reloj;

    public VentaService(
        IRepository<Articulo> articuloRepository,
        IArticuloQueryService articuloQueryService,
        IRepository<Venta> ventaRepository,
        IRepository<TurnoCaja> turnoRepository,
        IRepository<Cliente> clienteRepository,
        IUnitOfWork unitOfWork,
        IValidator<CrearVentaDto> crearVentaValidator,
        ITicketPrinterService ticketPrinterService,
        IRepository<Presupuesto> presupuestoRepository,
        IPresupuestoQueryService presupuestoQueryService,
        IRepository<ConfiguracionComercial> configuracionRepository,
        IRepository<Terminal> terminalRepository,
        IRepository<ComprobanteFiscal> comprobanteRepository,
        IFiscalService fiscalService,
        PresupuestoEmisionFiscal presupuestoEmision,
        TimeProvider reloj)
    {
        _articuloRepository = articuloRepository ?? throw new ArgumentNullException(nameof(articuloRepository));
        _articuloQueryService = articuloQueryService ?? throw new ArgumentNullException(nameof(articuloQueryService));
        _ventaRepository = ventaRepository ?? throw new ArgumentNullException(nameof(ventaRepository));
        _turnoRepository = turnoRepository ?? throw new ArgumentNullException(nameof(turnoRepository));
        _clienteRepository = clienteRepository ?? throw new ArgumentNullException(nameof(clienteRepository));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _crearVentaValidator = crearVentaValidator ?? throw new ArgumentNullException(nameof(crearVentaValidator));
        _ticketPrinterService = ticketPrinterService ?? throw new ArgumentNullException(nameof(ticketPrinterService));
        _presupuestoRepository = presupuestoRepository ?? throw new ArgumentNullException(nameof(presupuestoRepository));
        _presupuestoQueryService = presupuestoQueryService ?? throw new ArgumentNullException(nameof(presupuestoQueryService));
        _configuracionRepository = configuracionRepository ?? throw new ArgumentNullException(nameof(configuracionRepository));
        _terminalRepository = terminalRepository ?? throw new ArgumentNullException(nameof(terminalRepository));
        _comprobanteRepository = comprobanteRepository ?? throw new ArgumentNullException(nameof(comprobanteRepository));
        _fiscalService = fiscalService ?? throw new ArgumentNullException(nameof(fiscalService));
        _presupuestoEmision = presupuestoEmision ?? throw new ArgumentNullException(nameof(presupuestoEmision));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    public Task<ArticuloVentaDto?> BuscarPorCodigoBarrasAsync(string codigoBarras, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(codigoBarras))
        {
            return Task.FromResult<ArticuloVentaDto?>(null);
        }

        // Lectura sin tracking (Ley 8): las búsquedas no dejan entidades en el contexto del POS, que con
        // datos viejos provocarían conflictos de concurrencia falsos al vender (Ley 9 de persistencia).
        return _articuloQueryService.ObtenerParaVentaPorCodigoBarrasAsync(codigoBarras.Trim(), cancellationToken);
    }

    public Task<IReadOnlyList<ArticuloVentaDto>> BuscarPorTextoAsync(string termino, int limite = 15, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(termino))
        {
            return Task.FromResult<IReadOnlyList<ArticuloVentaDto>>(Array.Empty<ArticuloVentaDto>());
        }

        return _articuloQueryService.BuscarParaVentaAsync(termino.Trim(), limite, cancellationToken);
    }

    public async Task<VerificacionTicketDto> VerificarTicketAsync(
        IReadOnlyList<DetalleVentaDto> items,
        int? idPresupuestoOrigen = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);

        // Con un presupuesto vigente, el precio esperado de sus artículos es el pactado y no el del catálogo (PS-02).
        // Vencido, todo vuelve al catálogo (PS-03), así que no hay precios pactados que respetar.
        var preciosPactados = new Dictionary<int, decimal>();
        if (idPresupuestoOrigen is int idPresupuesto)
        {
            var presupuesto = await _presupuestoQueryService.ObtenerAsync(idPresupuesto, ObtenerHoy(), cancellationToken)
                ?? throw new DomainException($"No se encontró el presupuesto {idPresupuesto}.");

            if (presupuesto.EstaVigente)
            {
                preciosPactados = presupuesto.Items.ToDictionary(i => i.IdArticulo, i => i.PrecioUnitarioPactado);
            }
        }

        // Un artículo repetido en el ticket se verifica contra la cantidad total.
        var lineas = items
            .GroupBy(i => i.IdArticulo)
            .Select(g => (Item: g.First(), Cantidad: g.Sum(i => i.Cantidad)))
            .ToList();

        var disponibilidades = await _articuloQueryService.ObtenerDisponibilidadAsync(
            lineas.Select(l => l.Item.IdArticulo).ToList(),
            cancellationToken);
        var disponibilidadPorId = disponibilidades.ToDictionary(d => d.IdArticulo);

        var preciosActualizados = new List<PrecioActualizadoDto>();
        var faltantes = new List<FaltanteStockDto>();
        var noDisponibles = new List<string>();

        foreach (var (item, cantidad) in lineas)
        {
            if (!disponibilidadPorId.TryGetValue(item.IdArticulo, out var disponible))
            {
                noDisponibles.Add(item.Descripcion);
                continue;
            }

            var precioEsperado = preciosPactados.TryGetValue(item.IdArticulo, out var precioPactado)
                ? precioPactado
                : disponible.PrecioVenta;

            if (precioEsperado != item.PrecioUnitario)
            {
                preciosActualizados.Add(new PrecioActualizadoDto
                {
                    IdArticulo = disponible.IdArticulo,
                    Descripcion = disponible.Descripcion,
                    PrecioAnterior = item.PrecioUnitario,
                    PrecioActual = precioEsperado
                });
            }

            if (!disponible.EsServicio && cantidad > disponible.StockActual)
            {
                faltantes.Add(FaltantesStock.Crear(disponible, cantidad));
            }
        }

        return new VerificacionTicketDto
        {
            PreciosActualizados = preciosActualizados,
            Faltantes = faltantes,
            ArticulosNoDisponibles = noDisponibles
        };
    }

    public async Task<ArticuloVentaDto?> BuscarArticuloParaVentaAsync(string codigoOBusqueda, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(codigoOBusqueda))
        {
            return null;
        }

        // 1. Intentar coincidencia exacta de código de barras
        var porCodigo = await BuscarPorCodigoBarrasAsync(codigoOBusqueda, cancellationToken);
        if (porCodigo != null)
        {
            return porCodigo;
        }

        // 2. Intentar por texto si no hubo coincidencia por código
        var porTexto = await BuscarPorTextoAsync(codigoOBusqueda, 1, cancellationToken);
        return porTexto.Count > 0 ? porTexto[0] : null;
    }

    public async Task<VentaResponseDto> RegistrarVentaAsync(CrearVentaDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        await _crearVentaValidator.ValidateAndThrowAsync(dto, cancellationToken);

        // 1. Cargar los agregados involucrados. Ninguno se modifica hasta que pasen todas las validaciones:
        //    el DbContext vive mientras dura la pantalla del POS (H-19), y un agregado modificado por una
        //    venta rechazada se guardaría junto con la siguiente venta exitosa. Eso incluye al presupuesto de
        //    origen: acá solo se lo carga y se verifica que siga pendiente; se convierte recién en el paso 5.
        var turno = await _turnoRepository.GetByIdAsync(dto.IdTurno, cancellationToken);
        if (turno == null || turno.Estado != EstadoTurnoEnum.Abierto)
        {
            throw new CajaCerradaException();
        }

        // Solo el dueño del turno vende sobre él (MT-14): un Gerente puede cerrarlo, pero no operarlo.
        if (!turno.EsDe(dto.IdUsuario))
        {
            throw new TurnoAjenoException(MensajesDeTurno.TurnoAjeno(turno.Usuario?.NombreCompleto));
        }

        var hoy = ObtenerHoy();
        Presupuesto? presupuesto = null;
        if (dto.IdPresupuestoOrigen is int idPresupuestoOrigen)
        {
            presupuesto = await _presupuestoRepository.GetByIdWithIncludesAsync(idPresupuestoOrigen, cancellationToken, p => p.Detalles)
                ?? throw new DomainException($"No se encontró el presupuesto {idPresupuestoOrigen}.");

            if (presupuesto.Estado != EstadoPresupuestoEnum.Pendiente)
            {
                throw new TransicionPresupuestoInvalidaException(presupuesto.Estado, "convertir en venta");
            }
        }

        var idsArticulos = dto.Items.Select(i => i.IdArticulo).Distinct().ToList();
        var articulos = await _articuloRepository.FindAsync(
            a => idsArticulos.Contains(a.Id),
            includeDeleted: false,
            cancellationToken);
        var articulosPorId = articulos.ToDictionary(a => a.Id);

        Cliente? cliente = null;
        if (dto.IdCliente is int idCliente)
        {
            cliente = await _clienteRepository.GetByIdAsync(idCliente, includeDeleted: false, cancellationToken)
                ?? throw new DomainException($"No se encontró ningún cliente activo con el identificador {idCliente}.");
        }

        // 2. Armar la venta con los precios del servidor (D-11), no con los que envía la UI: el de catálogo o, si el
        //    ticket viene de un presupuesto vigente, el pactado (PS-02, PS-14). La regla vive en el agregado
        //    Presupuesto; si la cantidad supera la presupuestada lanza DomainException antes de modificar nada.
        var venta = Venta.Registrar(dto.IdTurno, dto.IdUsuario, dto.IdCliente, dto.IdPresupuestoOrigen, dto.IdListaOrigen);

        // Un artículo repetido en el ticket se compara contra la cantidad total.
        var cantidadesPorArticulo = dto.Items
            .GroupBy(i => i.IdArticulo)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Cantidad));

        foreach (var item in dto.Items)
        {
            if (!articulosPorId.TryGetValue(item.IdArticulo, out var articulo))
            {
                throw new DomainException($"El artículo '{item.Descripcion}' ya no está disponible: fue dado de baja.");
            }

            var precioEsperado = presupuesto?.ObtenerPrecioPactado(articulo.Id, cantidadesPorArticulo[articulo.Id], hoy)
                ?? articulo.PrecioVenta;

            if (precioEsperado != item.PrecioUnitario)
            {
                var origen = presupuesto is null ? string.Empty : $" respecto del presupuesto #{presupuesto.Id:D8}";
                throw new DomainException(
                    $"El precio de '{articulo.Descripcion}' cambió de {item.PrecioUnitario:C} a {precioEsperado:C}{origen}. Vuelva a cargar el artículo en el ticket.");
            }

            // La foto del costo de reposición se toma en el mismo momento que la del precio (RF-25).
            venta.AgregarItem(articulo.Id, item.Cantidad, precioEsperado, articulo.CostoReposicion, articulo.TratamientoIva);
        }

        venta.AplicarDescuento(dto.Descuento);

        foreach (var pago in dto.Pagos)
        {
            venta.ImputarPago(pago.MedioPago, pago.Monto, pago.ReferenciaPago);
        }

        venta.ValidarCierre();

        // 2b. Facturación electrónica (FE-31): solo rige si el comercio cargó su CUIT. Las validaciones fiscales se
        //     hacen ANTES de confirmar (FE-10, FE-20, FE-21): detectar en el mostrador un cobro que ARCA rechazaría.
        var datosFiscales = await PrepararDatosFiscalesAsync(venta, turno, cliente, cancellationToken);

        // 3. Verificar el stock de TODOS los artículos antes de descontar cualquiera (RF-10).
        //    venta.Detalles ya agrupa en una sola línea los artículos repetidos del ticket.
        var descuentosDeStock = venta.Detalles
            .Select(d => (Articulo: articulosPorId[d.IdArticulo], d.Cantidad))
            .Where(x => !x.Articulo.EsServicio)
            .ToList();

        foreach (var (articulo, cantidad) in descuentosDeStock)
        {
            articulo.VerificarStockDisponible(cantidad);
        }

        // 4. Último paso que puede fallar (límite de crédito): DebitarCuentaCorriente valida antes de modificar
        //    el saldo, así que si lanza todavía no se modificó ningún agregado. El cliente existe siempre que haya
        //    pagos en cuenta corriente, porque Venta.ImputarPago se los rechaza al Consumidor Final.
        if (cliente != null && venta.TotalCuentaCorriente > 0m)
        {
            cliente.DebitarCuentaCorriente(venta.TotalCuentaCorriente);
        }

        // 5. Con todo validado, se modifican los demás agregados. No hace falta UpdateAsync: este mismo contexto
        //    los cargó y su ChangeTracker detecta qué columnas cambiaron. La excepción es el presupuesto, que sí lo
        //    pide (igual que el Pedido en CompraService): el row_version vive en la raíz y un cambio de estado
        //    debe verificarse contra ella (PS-13).
        foreach (var (articulo, cantidad) in descuentosDeStock)
        {
            articulo.DescontarStock(cantidad);
        }

        // La cuenta corriente es deuda del cliente: no ingresa dinero a la gaveta (RF-15).
        turno.ImputarVenta(venta.TotalEfectivo, venta.TotalElectronico);

        if (presupuesto is not null)
        {
            presupuesto.RegistrarConversion();
            await _presupuestoRepository.UpdateAsync(presupuesto, cancellationToken);
        }

        await _ventaRepository.AddAsync(venta, cancellationToken);

        // 6. Un único SaveChanges: EF Core guarda la venta con sus ítems y pagos, el stock, el turno, la cuenta
        //    corriente y el presupuesto convertido en una sola transacción de SQL Server. O se guarda todo, o nada (RF-10). Si falla, la Unit of
        //    Work descarta los cambios en memoria para que no se guarden con la próxima venta.
        ComprobanteFiscal? comprobanteGuardado = null;
        try
        {
            if (datosFiscales is null)
            {
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
            else
            {
                comprobanteGuardado = await GuardarVentaConComprobanteAsync(venta, datosFiscales, cancellationToken);
            }
        }
        catch (ConflictoDeConcurrenciaException ex)
        {
            // La Unit of Work solo sabe que "algo" cambió entre la lectura y el guardado, no qué agregado. Ya
            // descartó el ChangeTracker, así que se relee el turno para diagnosticar: si otra terminal lo cerró
            // (MT-11, H3, H18), el cajero necesita ese motivo y no el genérico "otro usuario modificó los datos".
            var turnoActual = await _turnoRepository.GetByIdAsync(dto.IdTurno, cancellationToken);
            if (turnoActual == null || turnoActual.Estado != EstadoTurnoEnum.Abierto)
            {
                throw new CajaCerradaException(
                    "Su turno de caja fue cerrado desde otra terminal. La venta no se registró y el ticket se conserva.",
                    ex);
            }

            throw;
        }

        // Una unidad de trabajo por venta (D-15): se liberan las entidades guardadas para que la próxima venta lea
        // stock y rowversion frescos y no choque con un conflicto falso si otra terminal modificó esos artículos.
        _unitOfWork.DescartarCambios();

        // 7. Emisión fiscal (FE-11): la venta ya está confirmada, así que nada de lo que pase con ARCA puede hacerla
        //    fallar (RF-17). Lo que se imprime depende del estado en que haya quedado el comprobante.
        DatosFiscalesTicketDto? datosFiscalesTicket = null;
        if (datosFiscales is not null && comprobanteGuardado is not null)
        {
            var comprobanteEmitido = await EmitirSinFallarElCobroAsync(comprobanteGuardado, cancellationToken);
            datosFiscalesTicket = ArmarDatosFiscalesTicket(
                comprobanteEmitido,
                datosFiscales.Receptor,
                datosFiscales.CuitEmisor,
                datosFiscales.CondicionFiscalEmisor,
                venta);
        }

        var response = ArmarResponse(
            venta,
            cliente?.RazonSocialONombre,
            articulosPorId,
            dto.Pagos,
            datosFiscalesTicket);

        try
        {
            await _ticketPrinterService.ImprimirTicketVentaAsync(response, cancellationToken);
        }
        catch
        {
            // La venta ya está confirmada: una falla de la impresora no debe hacer creer al cajero que el cobro
            // falló (y llevarlo a cobrar de nuevo). Mismo criterio que el recibo de cobranza.
        }

        return response;
    }

    public async Task<VentaResponseDto?> ObtenerVentaPorIdAsync(int idVenta, CancellationToken cancellationToken = default)
    {
        try
        {
            var venta = await _ventaRepository.GetByIdWithIncludesAsync(
                idVenta,
                cancellationToken,
                v => v.Detalles,
                v => v.Pagos);
            if (venta is null)
            {
                return null;
            }

            // Los artículos y el cliente dados de baja también cuentan: la venta ya los incluyó.
            var idsArticulos = venta.Detalles.Select(d => d.IdArticulo).Distinct().ToList();
            var articulos = await _articuloRepository.FindAsync(
                a => idsArticulos.Contains(a.Id),
                includeDeleted: true,
                cancellationToken);

            Cliente? cliente = venta.IdCliente is int idCliente
                ? await _clienteRepository.GetByIdAsync(idCliente, includeDeleted: true, cancellationToken)
                : null;

            var datosFiscales = await ArmarDatosFiscalesDeVentaExistenteAsync(venta, cancellationToken);

            var pagos = venta.Pagos
                .Select(p => new PagoVentaDto
                {
                    MedioPago = p.MedioPago,
                    Monto = p.Monto,
                    ReferenciaPago = p.ReferenciaPago
                })
                .ToList();

            return ArmarResponse(
                venta,
                cliente?.RazonSocialONombre,
                articulos.ToDictionary(a => a.Id),
                pagos,
                datosFiscales);
        }
        finally
        {
            // Lectura pura: se liberan las entidades para que el POS no conserve datos viejos (D-15).
            _unitOfWork.DescartarCambios();
        }
    }

    public async Task ReimprimirTicketAsync(int idVenta, CancellationToken cancellationToken = default)
    {
        var response = await ObtenerVentaPorIdAsync(idVenta, cancellationToken)
            ?? throw new DomainException($"No se encontró la venta {idVenta}.");

        // A diferencia del cobro, acá la falla de la impresora sí se informa: quien reimprime pidió el ticket.
        await _ticketPrinterService.ImprimirTicketVentaAsync(response, cancellationToken);
    }

    public Task<IReadOnlyList<VentaResponseDto>> ListarVentasTurnoAsync(int idTurno, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyList<VentaResponseDto>>(Array.Empty<VentaResponseDto>());
    }

    /// <summary>
    /// Valida lo fiscal y fija el tipo, el punto de venta y el receptor del comprobante (FE-31). Devuelve <c>null</c>
    /// si la facturación no está activa (sin CUIT cargado) o si la venta no tiene importe (FE-30: sin operación
    /// onerosa no hay nada que documentar); en ambos casos la venta se registra como siempre, sin comprobante. No
    /// modifica ningún agregado: todo lo que puede fallar falla acá.
    /// </summary>
    /// <exception cref="TerminalSinPuntoVentaException">La terminal del turno no tiene punto de venta (FE-10).</exception>
    /// <exception cref="ReceptorNoIdentificadoException">El total alcanza el tope y no hay cliente (FE-20).</exception>
    /// <exception cref="DomainException">Cliente Responsable Inscripto sin CUIT (FE-21).</exception>
    private async Task<DatosFiscalesDeLaVenta?> PrepararDatosFiscalesAsync(
        Venta venta,
        TurnoCaja turno,
        Cliente? cliente,
        CancellationToken cancellationToken)
    {
        var configuracion = await _configuracionRepository.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken);
        if (configuracion is null || !configuracion.TieneDatosFiscales || venta.Total <= 0m)
        {
            return null;
        }

        var terminal = await _terminalRepository.GetByIdAsync(turno.IdTerminal, cancellationToken)
            ?? throw new DomainException($"No se encontró la terminal {turno.IdTerminal} del turno.");
        if (terminal.PuntoVenta is not int puntoVenta)
        {
            throw new TerminalSinPuntoVentaException(terminal.Nombre);
        }

        ReglasComprobanteFiscal.ExigirIdentificacionDelReceptor(
            configuracion.CondicionFiscalEmisor,
            venta.Total,
            configuracion.TopeConsumidorFinalAnonimo,
            cliente);

        var receptor = cliente is null ? ReceptorFiscal.ConsumidorFinalAnonimo() : ReceptorFiscal.Desde(cliente);
        var tipo = ReglasComprobanteFiscal.DeterminarTipo(configuracion.CondicionFiscalEmisor, receptor.CondicionIva);

        return new DatosFiscalesDeLaVenta(tipo, puntoVenta, receptor, configuracion.CuitEmisor!, configuracion.CondicionFiscalEmisor);
    }

    /// <summary>
    /// Guarda la venta y su comprobante en <c>PendienteDeEmision</c> en una transacción explícita (FE-33). El
    /// comprobante es otra raíz de agregado y referencia a la venta por identidad (FE-16): ese Id recién existe después
    /// del primer guardado. Mismo patrón que la decisión T-1 de <c>TerminoClasificacionService</c>: dos guardados y
    /// una transacción que los hace atómicos, de modo que no puede quedar una venta con facturación activa sin su
    /// comprobante. La emisión ante ARCA es posterior y nunca forma parte de esta transacción (RF-17).
    /// </summary>
    private async Task<ComprobanteFiscal> GuardarVentaConComprobanteAsync(
        Venta venta,
        DatosFiscalesDeLaVenta datos,
        CancellationToken cancellationToken)
    {
        await _unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            var comprobante = ComprobanteFiscal.Crear(venta.Id, datos.Tipo, datos.PuntoVenta, datos.Receptor, venta.Total);
            await _comprobanteRepository.AddAsync(comprobante, cancellationToken);
            await _unitOfWork.CommitTransactionAsync(cancellationToken);
            return comprobante;
        }
        catch
        {
            // Sin cancelación: deshacer no debe depender de que el usuario no haya cancelado. La venta ya guardada en la
            // transacción sigue en el Change Tracker aunque la base la haya revertido: sin descartarla, se guardaría
            // con la próxima operación del POS.
            await _unitOfWork.RollbackTransactionAsync(CancellationToken.None);
            _unitOfWork.DescartarCambios();
            throw;
        }
    }

    /// <summary>
    /// Lleva el comprobante recién guardado a su estado final sin poner en riesgo el cobro (FE-11, RF-17). La emisión
    /// corre con el presupuesto de tiempo configurado; si se agota, si el usuario cancela o si falla por cualquier
    /// otro motivo, la venta ya está confirmada y el comprobante queda donde lo dejó la emisión (la reserva del número
    /// se guarda antes de enviar, FE-12), así que se relee su estado y se imprime el ticket que corresponda: la
    /// factura si se autorizó, o el comprobante "No válido como factura" en cualquier otro caso. Nunca lanza.
    /// </summary>
    private async Task<ComprobanteFiscalDto> EmitirSinFallarElCobroAsync(
        ComprobanteFiscal comprobanteGuardado,
        CancellationToken cancellationToken)
    {
        try
        {
            using var presupuesto = new CancellationTokenSource(_presupuestoEmision.Duracion, _reloj);
            using var enlazado = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, presupuesto.Token);

            var emitido = await _fiscalService.EmitirAsync(comprobanteGuardado.IdVenta, enlazado.Token);
            if (emitido is not null)
            {
                return emitido;
            }
        }
        catch (Exception)
        {
            // Presupuesto agotado, cancelación del usuario o falla inesperada: contingencia. Aplicación no tiene dónde
            // registrar el motivo; el comprobante guarda el de su último intento.
        }

        try
        {
            var actual = await _fiscalService.ObtenerPorVentaAsync(comprobanteGuardado.IdVenta, CancellationToken.None);
            if (actual is not null)
            {
                return actual;
            }
        }
        catch (Exception)
        {
            // Ni siquiera se pudo releer: se imprime con lo que se guardó al confirmar la venta.
        }

        return FiscalService.Mapear(comprobanteGuardado);
    }

    /// <summary>
    /// Datos fiscales de una venta ya registrada, o <c>null</c> si no tiene comprobante o la facturación ya no tiene
    /// CUIT cargado. Usa el receptor del propio comprobante (la foto que se informó a ARCA, FE-17) y no el cliente actual.
    /// </summary>
    private async Task<DatosFiscalesTicketDto?> ArmarDatosFiscalesDeVentaExistenteAsync(
        Venta venta,
        CancellationToken cancellationToken)
    {
        int idVenta = venta.Id;
        var comprobantes = await _comprobanteRepository.FindAsync(c => c.IdVenta == idVenta, cancellationToken);
        if (comprobantes.Count == 0)
        {
            return null;
        }

        var configuracion = await _configuracionRepository.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken);
        if (configuracion is null || !configuracion.TieneDatosFiscales)
        {
            return null;
        }

        var comprobante = comprobantes[0];
        return ArmarDatosFiscalesTicket(
            FiscalService.Mapear(comprobante),
            comprobante.Receptor,
            configuracion.CuitEmisor!,
            configuracion.CondicionFiscalEmisor,
            venta);
    }

    /// <summary>
    /// Arma los datos fiscales del ticket (FE-22). El IVA contenido se recalcula con <see cref="DesgloseIva"/> sobre las
    /// fotos inmutables de los renglones (FE-07) y con el tipo del comprobante: en la Factura C es cero.
    /// </summary>
    private static DatosFiscalesTicketDto ArmarDatosFiscalesTicket(
        ComprobanteFiscalDto comprobante,
        ReceptorFiscal receptor,
        string cuitEmisor,
        CondicionFiscalEmisorEnum condicionEmisor,
        Venta venta)
    {
        var renglones = venta.Detalles
            .Select(d => new RenglonGravable(d.TratamientoIva, d.SubtotalItem))
            .ToList();
        var desglose = DesgloseIva.Calcular(renglones, venta.Descuento, comprobante.TipoComprobante);

        return new DatosFiscalesTicketDto
        {
            Comprobante = comprobante,
            CuitEmisor = cuitEmisor,
            CondicionFiscalEmisor = condicionEmisor,
            ReceptorTipoDocumento = receptor.TipoDocumento,
            ReceptorNumeroDocumento = receptor.NumeroDocumento,
            ReceptorCondicionIva = receptor.CondicionIva,
            IvaContenido = desglose.ImporteIva,
            ImporteNetoGravado = desglose.ImporteNetoGravado,
            ImporteExento = desglose.ImporteExento
        };
    }

    private static VentaResponseDto ArmarResponse(
        Venta venta,
        string? clienteNombre,
        Dictionary<int, Articulo> articulosPorId,
        IReadOnlyList<PagoVentaDto> pagos,
        DatosFiscalesTicketDto? datosFiscales)
    {
        return new VentaResponseDto
        {
            IdVenta = venta.Id,
            IdTurno = venta.IdTurno,
            IdUsuario = venta.IdUsuario,
            IdCliente = venta.IdCliente,
            ClienteNombre = clienteNombre ?? "Consumidor Final",
            IdPresupuestoOrigen = venta.IdPresupuestoOrigen,
            IdListaOrigen = venta.IdListaOrigen,
            FechaHora = venta.FechaHora,
            Subtotal = venta.Subtotal,
            Descuento = venta.Descuento,
            Total = venta.Total,
            Items = venta.Detalles
                .Select(d => new DetalleVentaDto
                {
                    IdArticulo = d.IdArticulo,
                    CodigoBarras = articulosPorId[d.IdArticulo].CodigoBarras,
                    Descripcion = articulosPorId[d.IdArticulo].Descripcion,
                    Cantidad = d.Cantidad,
                    PrecioUnitario = d.PrecioUnitario
                })
                .ToList(),
            Pagos = pagos,
            DatosFiscales = datosFiscales
        };
    }

    /// <summary>
    /// Lo que se decide antes de confirmar la venta y se necesita después para emitir e imprimir: tipo, punto de venta
    /// y receptor del comprobante (FE-05, FE-10, FE-17) y el emisor (FE-03).
    /// </summary>
    private sealed record DatosFiscalesDeLaVenta(
        TipoComprobanteFiscalEnum Tipo,
        int PuntoVenta,
        ReceptorFiscal Receptor,
        string CuitEmisor,
        CondicionFiscalEmisorEnum CondicionFiscalEmisor);

    /// <summary>
    /// Fecha calendario local de hoy (PS-09), tomada del <see cref="TimeProvider"/> para que la vigencia sea testeable.
    /// </summary>
    private DateOnly ObtenerHoy()
    {
        return DateOnly.FromDateTime(_reloj.GetLocalNow().DateTime);
    }
}
