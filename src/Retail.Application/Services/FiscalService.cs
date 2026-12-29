using System.Globalization;
using System.Linq.Expressions;
using Retail.Application.DTOs.Fiscal;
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
/// Orquestación de la facturación electrónica (Módulo 5.2, RF-16 a RF-18). Lleva un <see cref="ComprobanteFiscal"/>
/// desde <c>PendienteDeEmision</c> hasta <c>Autorizado</c> o <c>Rechazado</c> hablando con ARCA a través de
/// <see cref="IArcaClient"/>. Las ideas centrales, con sus decisiones del plan:
/// <list type="bullet">
/// <item><description>Registro de intención (FE-12): el número se reserva y se <b>guarda antes de enviar</b>. Si la
/// PC se apaga, o se cancela la operación, a mitad de camino, el comprobante queda <c>Incierto</c> con su número y
/// se concilia después consultando a ARCA: nunca se emite dos veces.</description></item>
/// <item><description>Talonario limpio (FE-13): antes de reservar un número se concilian los inciertos previos del
/// mismo talonario, porque ARCA exige numeración correlativa.</description></item>
/// <item><description>Un 10016 nunca es un rechazo (FE-14): se consulta el número antes de decidir.</description></item>
/// <item><description>Ninguna falla de ARCA se lanza como excepción (RF-17): se refleja en el estado del
/// comprobante. Solo se propaga <see cref="OperationCanceledException"/>.</description></item>
/// <item><description>Un resultado ya recibido de ARCA nunca se pierde (FE-35): los guardados que lo registran
/// (autorización, rechazo, liberación del número, conciliación e intentos fallidos) usan
/// <see cref="CancellationToken.None"/>. Si el presupuesto de tiempo del cobro vence justo después de recibir el CAE,
/// cancelar el guardado dejaría una factura autorizada en ARCA sin su CAE en la base. En cambio, la reserva del
/// número sí es cancelable: antes de enviar no hay nada que perder.</description></item>
/// </list>
/// Una operación equivale a una unidad de trabajo (D-15): al terminar se liberan las entidades del contexto. Cada
/// transición se guarda por separado y un conflicto de <c>rowversion</c> (otro proceso tocó el comprobante) se resuelve
/// releyéndolo y devolviendo su estado actual, sin reintentar.
/// </summary>
public class FiscalService : IFiscalService
{
    private const string MensajeSoloGerente = "Solo un Gerente puede reintentar comprobantes fiscales.";

    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

    private readonly IRepository<ComprobanteFiscal> _comprobantes;
    private readonly IRepository<Venta> _ventas;
    private readonly IRepository<LiquidacionCuentaCorriente> _liquidaciones;
    private readonly IRepository<Articulo> _articulos;
    private readonly IRepository<Cliente> _clientes;
    private readonly IRepository<ConfiguracionComercial> _configuraciones;
    private readonly IRepository<Usuario> _usuarios;
    private readonly IRepository<Terminal> _terminales;
    private readonly IComprobanteFiscalQueryService _consultas;
    private readonly ITurnoQueryService _turnos;
    private readonly ITerminalLocal _terminalLocal;
    private readonly IArcaClient _arca;
    private readonly IBloqueoCuentaCorriente _bloqueo;
    private readonly IUnitOfWork _unitOfWork;
    private readonly PresupuestoEmisionFiscal _presupuestoEmision;
    private readonly TimeProvider _reloj;

    public FiscalService(
        IRepository<ComprobanteFiscal> comprobantes,
        IRepository<Venta> ventas,
        IRepository<LiquidacionCuentaCorriente> liquidaciones,
        IRepository<Articulo> articulos,
        IRepository<Cliente> clientes,
        IRepository<ConfiguracionComercial> configuraciones,
        IRepository<Usuario> usuarios,
        IRepository<Terminal> terminales,
        IComprobanteFiscalQueryService consultas,
        ITurnoQueryService turnos,
        ITerminalLocal terminalLocal,
        IArcaClient arca,
        IBloqueoCuentaCorriente bloqueo,
        IUnitOfWork unitOfWork,
        PresupuestoEmisionFiscal presupuestoEmision,
        TimeProvider reloj)
    {
        _comprobantes = comprobantes ?? throw new ArgumentNullException(nameof(comprobantes));
        _ventas = ventas ?? throw new ArgumentNullException(nameof(ventas));
        _liquidaciones = liquidaciones ?? throw new ArgumentNullException(nameof(liquidaciones));
        _articulos = articulos ?? throw new ArgumentNullException(nameof(articulos));
        _clientes = clientes ?? throw new ArgumentNullException(nameof(clientes));
        _configuraciones = configuraciones ?? throw new ArgumentNullException(nameof(configuraciones));
        _usuarios = usuarios ?? throw new ArgumentNullException(nameof(usuarios));
        _terminales = terminales ?? throw new ArgumentNullException(nameof(terminales));
        _consultas = consultas ?? throw new ArgumentNullException(nameof(consultas));
        _turnos = turnos ?? throw new ArgumentNullException(nameof(turnos));
        _terminalLocal = terminalLocal ?? throw new ArgumentNullException(nameof(terminalLocal));
        _arca = arca ?? throw new ArgumentNullException(nameof(arca));
        _bloqueo = bloqueo ?? throw new ArgumentNullException(nameof(bloqueo));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _presupuestoEmision = presupuestoEmision ?? throw new ArgumentNullException(nameof(presupuestoEmision));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    /// <summary>Cómo terminó la conciliación de un comprobante incierto con ARCA.</summary>
    private enum ResultadoConciliacion
    {
        /// <summary>El comprobante dejó de estar incierto (autorizado, rechazado o liberado).</summary>
        Resuelta = 1,

        /// <summary>No se pudo concluir: el comprobante sigue incierto.</summary>
        SigueIncierto = 2,

        /// <summary>ARCA confirmó que el número no existe. No se tocó el comprobante.</summary>
        NoExiste = 3
    }

    public Task<ComprobanteFiscalDto?> EmitirAsync(int idVenta, CancellationToken cancellationToken = default)
    {
        return EmitirAsync(c => c.IdVenta == idVenta, cancellationToken);
    }

    public Task<ComprobanteFiscalDto?> EmitirPorLiquidacionAsync(int idLiquidacion, CancellationToken cancellationToken = default)
    {
        return EmitirAsync(c => c.IdLiquidacion == idLiquidacion, cancellationToken);
    }

    public Task<ComprobanteFiscalDto?> ObtenerPorVentaAsync(int idVenta, CancellationToken cancellationToken = default)
    {
        return ObtenerAsync(c => c.IdVenta == idVenta, cancellationToken);
    }

    public Task<ComprobanteFiscalDto?> ObtenerPorLiquidacionAsync(int idLiquidacion, CancellationToken cancellationToken = default)
    {
        return ObtenerAsync(c => c.IdLiquidacion == idLiquidacion, cancellationToken);
    }

    private async Task<ComprobanteFiscalDto?> EmitirAsync(
        Expression<Func<ComprobanteFiscal, bool>> criterio,
        CancellationToken cancellationToken)
    {
        try
        {
            var existentes = await _comprobantes.FindAsync(criterio, cancellationToken);
            if (existentes.Count == 0)
            {
                return null;
            }

            var comprobante = existentes[0];

            if (!comprobante.EstaAutorizado)
            {
                comprobante = await ProcesarResolviendoConflictosAsync(comprobante, cancellationToken);
            }

            return Mapear(comprobante);
        }
        finally
        {
            _unitOfWork.DescartarCambios();
        }
    }

    private async Task<ComprobanteFiscalDto?> ObtenerAsync(
        Expression<Func<ComprobanteFiscal, bool>> criterio,
        CancellationToken cancellationToken)
    {
        try
        {
            var existentes = await _comprobantes.FindAsync(criterio, cancellationToken);
            return existentes.Count == 0 ? null : Mapear(existentes[0]);
        }
        finally
        {
            _unitOfWork.DescartarCambios();
        }
    }

    public async Task<ComprobanteFiscalDto?> FacturarVentaAsync(
        int idActor,
        int idVenta,
        int? idClienteReceptor,
        CancellationToken cancellationToken = default)
    {
        ComprobanteFiscalDto creado;
        try
        {
            var actor = await AutorizacionGerente.ExigirActivoAsync(_usuarios, idActor, cancellationToken);
            var venta = await _ventas.GetByIdWithIncludesAsync(idVenta, cancellationToken, v => v.Pagos)
                ?? throw new DomainException($"No se encontró la venta {idVenta}.");
            await ExigirAlcanceDelActorAsync(actor, venta, "facturar", cancellationToken);

            var configuracion = await ExigirFacturacionActivaAsync(cancellationToken);

            // FE-30: sin operación onerosa no hay nada que documentar.
            if (venta.Total <= 0m)
            {
                throw new DomainException($"La venta N.º {idVenta} no tiene importe: no se factura.");
            }

            // Una venta de cuenta corriente puede estar liquidándose en otra terminal: el bloqueo evita que termine en dos
            // facturas (LQ-18).
            await using var bloqueo = venta is { IdCliente: int idClienteDeLaCuenta, TotalCuentaCorriente: > 0m }
                ? await _bloqueo.AdquirirAsync(idClienteDeLaCuenta, cancellationToken)
                : null;

            var liquidaciones = await _liquidaciones.FindAsync(
                l => l.Ventas.Any(v => v.IdVenta == idVenta && !v.SoloCobro), cancellationToken);
            if (liquidaciones.Count > 0)
            {
                throw new DomainException(
                    $"La venta N.º {idVenta} se cobró en la liquidación N.º {liquidaciones[0].Id}: se factura con ella, desde Clientes.");
            }

            // La consulta previa da el mensaje claro del caso normal; el índice único de IdVenta es la garantía final
            // cuando dos terminales facturan a la vez (R-1).
            var existentes = await _comprobantes.FindAsync(c => c.IdVenta == idVenta, cancellationToken);
            if (existentes.Count > 0)
            {
                throw VentaYaFacturada(idVenta);
            }

            var cliente = await ObtenerReceptorAsync(venta, idClienteReceptor, cancellationToken);
            ReglasComprobanteFiscal.ExigirIdentificacionDelReceptor(
                configuracion.CondicionFiscalEmisor,
                venta.Total,
                configuracion.TopeConsumidorFinalAnonimo,
                cliente);

            var receptor = cliente is null ? ReceptorFiscal.ConsumidorFinalAnonimo() : ReceptorFiscal.Desde(cliente);
            var tipo = ReglasComprobanteFiscal.DeterminarTipo(configuracion.CondicionFiscalEmisor, receptor.CondicionIva);
            int puntoVenta = await ObtenerPuntoVentaDeLaTerminalLocalAsync(cancellationToken);

            // VF-09: la venta no se toca. El receptor vive en el comprobante, como foto.
            var comprobante = ComprobanteFiscal.Crear(idVenta, tipo, puntoVenta, receptor, venta.Total);
            await _comprobantes.AddAsync(comprobante, cancellationToken);

            try
            {
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
            catch (RestriccionDeUnicidadException)
            {
                // Otra terminal facturó la misma venta entre la consulta y el guardado.
                throw VentaYaFacturada(idVenta);
            }

            creado = Mapear(comprobante);
        }
        finally
        {
            _unitOfWork.DescartarCambios();
        }

        // VF-07: mismo camino y mismo presupuesto de tiempo que el cobro. Si ARCA falla, el comprobante queda
        // pendiente o incierto para la Consola Fiscal y acá se devuelve su estado actual.
        return await EmisionFiscalAcotada.EmitirSinFallarAsync(
            token => EmitirAsync(idVenta, token),
            token => ObtenerPorVentaAsync(idVenta, token),
            creado,
            _presupuestoEmision,
            _reloj,
            cancellationToken);
    }

    public async Task<ComprobanteFiscalDto> FacturarLiquidacionAsync(
        int idActor,
        int idLiquidacion,
        CancellationToken cancellationToken = default)
    {
        ComprobanteFiscalDto creado;
        try
        {
            await AutorizacionGerente.ExigirActivoAsync(_usuarios, idActor, cancellationToken);
            var liquidacion = await _liquidaciones.GetByIdAsync(idLiquidacion, cancellationToken)
                ?? throw LiquidacionInexistente(idLiquidacion);
            var configuracion = await ExigirFacturacionActivaAsync(cancellationToken);

            if (liquidacion.TotalFacturable <= 0m)
            {
                throw new DomainException($"La liquidación N.º {idLiquidacion} no tiene ventas para facturar.");
            }

            if ((await _comprobantes.FindAsync(c => c.IdLiquidacion == idLiquidacion, cancellationToken)).Count > 0)
            {
                throw LiquidacionYaFacturada(idLiquidacion);
            }

            var cliente = await _clientes.GetByIdAsync(liquidacion.IdCliente, includeDeleted: true, cancellationToken)
                ?? throw new DomainException($"No se encontró el cliente {liquidacion.IdCliente} de la liquidación.");
            ReglasComprobanteFiscal.ExigirIdentificacionDelReceptor(
                configuracion.CondicionFiscalEmisor,
                liquidacion.TotalFacturable,
                configuracion.TopeConsumidorFinalAnonimo,
                cliente);

            var receptor = ReceptorFiscal.Desde(cliente);
            var tipo = ReglasComprobanteFiscal.DeterminarTipo(configuracion.CondicionFiscalEmisor, receptor.CondicionIva);
            int puntoVenta = await ObtenerPuntoVentaDeLaTerminalLocalAsync(cancellationToken);
            var comprobante = ComprobanteFiscal.CrearParaLiquidacion(
                idLiquidacion, tipo, puntoVenta, receptor, liquidacion.TotalFacturable);
            await _comprobantes.AddAsync(comprobante, cancellationToken);

            try
            {
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
            catch (RestriccionDeUnicidadException)
            {
                throw LiquidacionYaFacturada(idLiquidacion);
            }

            creado = Mapear(comprobante);
        }
        finally
        {
            _unitOfWork.DescartarCambios();
        }

        return await EmisionFiscalAcotada.EmitirSinFallarAsync(
            token => EmitirPorLiquidacionAsync(idLiquidacion, token),
            token => ObtenerPorLiquidacionAsync(idLiquidacion, token),
            creado,
            _presupuestoEmision,
            _reloj,
            cancellationToken);
    }

    public async Task<FacturaPdfDto> ObtenerFacturaPdfAsync(
        int idActor,
        int idVenta,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var actor = await AutorizacionGerente.ExigirActivoAsync(_usuarios, idActor, cancellationToken);
            var venta = await _ventas.GetByIdWithIncludesAsync(idVenta, cancellationToken, v => v.Detalles, v => v.Pagos)
                ?? throw new DomainException($"No se encontró la venta {idVenta}.");
            await ExigirAlcanceDelActorAsync(actor, venta, "descargar la factura de", cancellationToken);

            var comprobantes = await _comprobantes.FindAsync(c => c.IdVenta == idVenta, cancellationToken);
            if (comprobantes.Count == 0 || !comprobantes[0].EstaAutorizado)
            {
                throw new DomainException($"La venta N.º {idVenta} no tiene una factura autorizada para descargar.");
            }

            return await ArmarFacturaPdfAsync(comprobantes[0], DocumentoFacturable.Desde(venta), cancellationToken);
        }
        finally
        {
            _unitOfWork.DescartarCambios();
        }
    }

    public async Task<FacturaPdfDto> ObtenerFacturaPdfDeLiquidacionAsync(
        int idActor,
        int idLiquidacion,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await AutorizacionGerente.ExigirActivoAsync(_usuarios, idActor, cancellationToken);
            var liquidacion = await _liquidaciones.GetByIdWithIncludesAsync(idLiquidacion, cancellationToken, l => l.Renglones)
                ?? throw LiquidacionInexistente(idLiquidacion);

            var comprobantes = await _comprobantes.FindAsync(c => c.IdLiquidacion == idLiquidacion, cancellationToken);
            if (comprobantes.Count == 0 || !comprobantes[0].EstaAutorizado)
            {
                throw new DomainException($"La liquidación N.º {idLiquidacion} no tiene una factura autorizada para descargar.");
            }

            return await ArmarFacturaPdfAsync(comprobantes[0], DocumentoFacturable.Desde(liquidacion), cancellationToken);
        }
        finally
        {
            _unitOfWork.DescartarCambios();
        }
    }

    private async Task<FacturaPdfDto> ArmarFacturaPdfAsync(
        ComprobanteFiscal comprobante,
        DocumentoFacturable documento,
        CancellationToken cancellationToken)
    {
        var configuracion = await _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken);
        if (configuracion is null || !configuracion.TieneDatosFiscales || !configuracion.TieneDatosEmisorCompletos)
        {
            throw new DomainException("Complete los datos del emisor en Ajustes para descargar la factura.");
        }

        var emisor = new EmisorFacturaDto
        {
            RazonSocial = configuracion.RazonSocialEmisor!,
            DomicilioComercial = configuracion.DomicilioComercialEmisor!,
            Cuit = configuracion.CuitEmisor!,
            CondicionFiscal = configuracion.CondicionFiscalEmisor,
            IngresosBrutos = configuracion.IngresosBrutosEmisor!,
            InicioActividades = configuracion.InicioActividadesEmisor!.Value
        };

        var receptor = await ArmarReceptorFacturaAsync(comprobante.Receptor, cancellationToken);
        var comprobanteDto = Mapear(comprobante);

        // Los artículos dados de baja también cuentan: la venta ya los incluyó.
        var idsArticulos = documento.Renglones.Select(d => d.IdArticulo).Distinct().ToList();
        var articulos = (await _articulos.FindAsync(a => idsArticulos.Contains(a.Id), includeDeleted: true, cancellationToken))
            .ToDictionary(a => a.Id);

        // En la Factura C no se discrimina IVA: los renglones llevan solo el precio final.
        bool discriminaIva = comprobante.TipoComprobante != TipoComprobanteFiscalEnum.FacturaC;
        var renglones = documento.Renglones
            .Select(d => ArmarRenglonFactura(d, articulos.GetValueOrDefault(d.IdArticulo), discriminaIva))
            .ToList();

        var desglose = documento.CalcularDesglose(comprobante.TipoComprobante);

        return new FacturaPdfDto
        {
            Emisor = emisor,
            Comprobante = comprobanteDto,
            Receptor = receptor,
            CondicionVenta = documento.EsCuentaCorriente
                ? CondicionVentaFacturaEnum.CuentaCorriente
                : CondicionVentaFacturaEnum.Contado,
            Renglones = renglones,
            Subtotal = documento.Subtotal,
            Descuento = documento.Descuento,
            Total = documento.Total,
            ImporteNetoGravado = desglose.ImporteNetoGravado,
            ImporteExento = desglose.ImporteExento,
            ImporteIva = desglose.ImporteIva,
            Alicuotas = desglose.Alicuotas
                .Select(a => new AlicuotaFacturaDto
                {
                    AlicuotaPorcentaje = ReglasComprobanteFiscal.PorcentajeIva(a.Tratamiento) * 100m,
                    ImporteNetoGravado = a.BaseImponible,
                    ImporteIva = a.Importe
                })
                .ToList(),
            DatosQr = ArmarDatosFiscalesTicket(
                comprobanteDto,
                comprobante.Receptor,
                configuracion.CuitEmisor!,
                configuracion.CondicionFiscalEmisor,
                documento)
        };
    }

    public Task<ComprobantesFiscalesPaginadosDto> ListarNoAutorizadosAsync(
        ConsultaComprobantesFiscalesDto consulta,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consulta);

        return _consultas.ListarNoAutorizadosAsync(consulta, cancellationToken);
    }

    public async Task<ReintentoLoteResultadoDto> ReintentarLoteAsync(
        int idActor,
        IReadOnlyList<int> idsComprobantes,
        IProgress<int>? progreso = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(idsComprobantes);

        await AutorizacionGerente.ExigirAsync(_usuarios, idActor, MensajeSoloGerente, cancellationToken);

        try
        {
            var ids = idsComprobantes.Distinct().ToList();
            var pedidos = await _comprobantes.FindAsync(
                c => ids.Contains(c.Id) && c.Estado != EstadoComprobanteFiscalEnum.Autorizado,
                cancellationToken);

            // La numeración es correlativa por talonario (FE-13, FE-23): dentro de cada uno, primero los inciertos por
            // número (resolverlos libera o confirma sus números) y después el resto por antigüedad.
            var ordenados = pedidos
                .OrderBy(c => c.PuntoVenta)
                .ThenBy(c => (int)c.TipoComprobante)
                .ThenBy(c => c.Estado == EstadoComprobanteFiscalEnum.Incierto ? 0 : 1)
                .ThenBy(c => c.Estado == EstadoComprobanteFiscalEnum.Incierto ? c.NumeroComprobante ?? int.MaxValue : c.Id)
                .Select(c => c.Id)
                .ToList();

            var actualizados = new List<ComprobanteFiscalDto>();
            int procesados = 0;
            int autorizados = 0;
            int rechazados = 0;
            int sinResolver = 0;

            foreach (var id in ordenados)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // Se relee cada comprobante: un conflicto de concurrencia del anterior descarta el contexto entero, y
                // un comprobante cargado de antemano quedaría sin seguimiento (sus cambios no se guardarían).
                var comprobante = await CargarAsync(id, cancellationToken);
                if (comprobante is null)
                {
                    continue;
                }

                try
                {
                    if (!comprobante.EstaAutorizado)
                    {
                        comprobante = await ProcesarResolviendoConflictosAsync(comprobante, cancellationToken);
                    }

                    switch (comprobante.Estado)
                    {
                        case EstadoComprobanteFiscalEnum.Autorizado:
                            autorizados++;
                            break;
                        case EstadoComprobanteFiscalEnum.Rechazado:
                            rechazados++;
                            break;
                        default:
                            sinResolver++;
                            break;
                    }
                }
                catch (DomainException)
                {
                    // Un dato del comprobante no admite el reintento (por ejemplo, el rearmado de un cliente
                    // Responsable Inscripto sin CUIT): ese comprobante queda sin resolver y el lote sigue.
                    sinResolver++;
                }

                actualizados.Add(Mapear(comprobante));
                procesados++;
                progreso?.Report(procesados);
            }

            return new ReintentoLoteResultadoDto
            {
                TotalProcesados = procesados,
                TotalAutorizados = autorizados,
                TotalRechazados = rechazados,
                TotalSinResolver = sinResolver,
                ComprobantesActualizados = actualizados
            };
        }
        finally
        {
            _unitOfWork.DescartarCambios();
        }
    }

    public Task<bool> VerificarServicioAsync(CancellationToken cancellationToken = default)
    {
        return _arca.VerificarSaludAsync(cancellationToken);
    }

    /// <summary>
    /// Alcance por rol (VF-13): el Gerente opera sobre cualquier venta; los demás roles, solo sobre las del turno abierto
    /// de la terminal de esta PC. La regla vive acá y no solo en la vista: ocultar un botón no es un control de acceso.
    /// </summary>
    private async Task ExigirAlcanceDelActorAsync(
        Usuario actor,
        Venta venta,
        string accion,
        CancellationToken cancellationToken)
    {
        if (actor.EsGerente())
        {
            return;
        }

        var turno = _terminalLocal.IdTerminal is int idTerminal
            ? await _turnos.ObtenerAbiertoDeTerminalAsync(idTerminal, cancellationToken)
            : null;

        if (turno is null || turno.IdTurno != venta.IdTurno)
        {
            throw new OperacionNoAutorizadaException(
                $"Solo puede {accion} las ventas del turno abierto de esta terminal. Pida a un Gerente que lo haga.");
        }
    }

    /// <summary>
    /// El cliente que figura como receptor de la factura posterior (VF-08, VF-10). Con un pago en cuenta corriente el
    /// receptor es siempre el cliente de la venta: facturarle a otro una deuda que está en la cuenta de un cliente
    /// confunde la cobranza. Si no, vale el elegido; sin elección, el cliente de la venta; sin ninguno, consumidor final.
    /// </summary>
    private async Task<Cliente?> ObtenerReceptorAsync(Venta venta, int? idClienteReceptor, CancellationToken cancellationToken)
    {
        if (venta.TotalCuentaCorriente > 0m && idClienteReceptor is not null && idClienteReceptor != venta.IdCliente)
        {
            throw new DomainException(
                "La venta tiene un pago en cuenta corriente: la factura debe emitirse al cliente de la venta.");
        }

        if (idClienteReceptor is int idElegido)
        {
            return await _clientes.GetByIdAsync(idElegido, includeDeleted: false, cancellationToken)
                ?? throw new DomainException($"No se encontró ningún cliente activo con el identificador {idElegido}.");
        }

        // El cliente de la venta pudo darse de baja después de comprar: sus datos fiscales siguen valiendo.
        return venta.IdCliente is int idCliente
            ? await _clientes.GetByIdAsync(idCliente, includeDeleted: true, cancellationToken)
            : null;
    }

    /// <summary>
    /// Punto de venta de la terminal desde la que se factura (VF-12), no el de la terminal de la venta: el número se
    /// reserva en la base (FE-12), así que no depende del sidecar de la terminal original.
    /// </summary>
    private async Task<int> ObtenerPuntoVentaDeLaTerminalLocalAsync(CancellationToken cancellationToken)
    {
        var idTerminal = _terminalLocal.IdTerminal
            ?? throw new DomainException("Esta PC no está activada como terminal. Pida a un Gerente que la active antes de facturar.");

        var terminal = await _terminales.GetByIdAsync(idTerminal, cancellationToken)
            ?? throw new DomainException("Esta PC no está activada como terminal: la terminal registrada ya no existe. Pida a un Gerente que la active de nuevo.");

        return terminal.PuntoVenta ?? throw new TerminalSinPuntoVentaException(terminal.Nombre);
    }

    private async Task<ConfiguracionComercial> ExigirFacturacionActivaAsync(CancellationToken cancellationToken)
    {
        var configuracion = await _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken);
        return configuracion is { TieneDatosFiscales: true }
            ? configuracion
            : throw new DomainException("La facturación no está activa: cargue el CUIT del comercio en Ajustes.");
    }

    /// <summary>Lee lo que documenta el comprobante, sea una venta o una liquidación (LQ-17).</summary>
    private async Task<DocumentoFacturable> ObtenerDocumentoAsync(ComprobanteFiscal comprobante, CancellationToken cancellationToken)
    {
        if (comprobante.IdLiquidacion is int idLiquidacion)
        {
            return DocumentoFacturable.Desde(
                await _liquidaciones.GetByIdWithIncludesAsync(idLiquidacion, cancellationToken, l => l.Renglones)
                    ?? throw LiquidacionInexistente(idLiquidacion));
        }

        int idVenta = comprobante.IdVenta!.Value;
        return DocumentoFacturable.Desde(
            await _ventas.GetByIdWithIncludesAsync(idVenta, cancellationToken, v => v.Detalles)
                ?? throw new DomainException($"No se encontró la venta {idVenta} del comprobante."));
    }

    private static DomainException LiquidacionInexistente(int idLiquidacion)
    {
        return new DomainException($"No se encontró la liquidación {idLiquidacion}.");
    }

    private static DomainException LiquidacionYaFacturada(int idLiquidacion)
    {
        return new DomainException($"La liquidación N.º {idLiquidacion} ya tiene comprobante fiscal.");
    }

    private static DomainException VentaYaFacturada(int idVenta)
    {
        return new DomainException($"La venta N.º {idVenta} ya tiene comprobante fiscal.");
    }

    /// <summary>
    /// Receptor del PDF: el documento y la condición salen del comprobante (la foto que se informó a ARCA); el nombre y
    /// el domicilio, del cliente con ese documento si existe (la factura puede haber salido a otro cliente que el de la
    /// venta, VF-09).
    /// </summary>
    private async Task<ReceptorFacturaDto> ArmarReceptorFacturaAsync(ReceptorFiscal receptor, CancellationToken cancellationToken)
    {
        Cliente? cliente = null;
        if (receptor.TipoDocumento is TipoDocumentoEnum tipoDocumento && receptor.NumeroDocumento is string numero)
        {
            var coincidencias = await _clientes.FindAsync(
                c => c.TipoDocumento == tipoDocumento && c.NumeroDocumento == numero,
                includeDeleted: true,
                cancellationToken);
            cliente = coincidencias.Count > 0 ? coincidencias[0] : null;
        }

        return new ReceptorFacturaDto
        {
            Nombre = cliente?.RazonSocialONombre ?? "Consumidor Final",
            DomicilioFiscal = cliente?.DomicilioFiscal,
            TipoDocumento = receptor.TipoDocumento,
            NumeroDocumento = receptor.NumeroDocumento,
            CondicionIva = receptor.CondicionIva
        };
    }

    private static RenglonFacturaDto ArmarRenglonFactura(DocumentoFacturable.Renglon detalle, Articulo? articulo, bool discriminaIva)
    {
        decimal alicuota = ReglasComprobanteFiscal.PorcentajeIva(detalle.TratamientoIva);
        decimal divisor = discriminaIva ? 1m + alicuota : 1m;

        return new RenglonFacturaDto
        {
            Descripcion = detalle.Descripcion ?? articulo?.Descripcion ?? $"Artículo {detalle.IdArticulo}",
            Cantidad = detalle.Cantidad,
            PrecioUnitario = detalle.PrecioUnitario,
            Bonificacion = detalle.Bonificacion,
            BonificacionSinIva = ReglasMonetarias.Redondear(detalle.Bonificacion / divisor),
            TratamientoIva = detalle.TratamientoIva,
            AlicuotaPorcentaje = discriminaIva ? alicuota * 100m : 0m,
            Importe = detalle.Importe,
            PrecioUnitarioSinIva = ReglasMonetarias.Redondear(detalle.PrecioUnitario / divisor),
            ImporteSinIva = ReglasMonetarias.Redondear(detalle.Importe / divisor)
        };
    }

    /// <summary>
    /// Procesa el comprobante y, si otro proceso lo modificó al mismo tiempo (conflicto de <c>rowversion</c>), devuelve
    /// su estado actual sin reintentar: quien ganó ya hizo el trabajo, y reevaluar es decisión del próximo llamador.
    /// </summary>
    private async Task<ComprobanteFiscal> ProcesarResolviendoConflictosAsync(
        ComprobanteFiscal comprobante,
        CancellationToken cancellationToken)
    {
        int id = comprobante.Id;
        try
        {
            await ProcesarAsync(comprobante, cancellationToken);
            return comprobante;
        }
        catch (ConflictoDeConcurrenciaException)
        {
            // La Unit of Work ya descartó los cambios: se relee el estado que dejó el otro proceso.
            return await CargarAsync(id, cancellationToken) ?? comprobante;
        }
    }

    /// <summary>
    /// El corazón del servicio (secciones 6.2 y 8 del plan): lleva el comprobante un paso adelante según su estado y
    /// guarda cada transición. Una cancelación después de reservar el número deja el comprobante guardado como
    /// <c>Incierto</c>: es el registro de intención el que garantiza que nunca se pierda un número reservado.
    /// </summary>
    private async Task ProcesarAsync(ComprobanteFiscal comprobante, CancellationToken cancellationToken)
    {
        var configuracion = await _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken);
        if (configuracion is null || !configuracion.TieneDatosFiscales)
        {
            await RegistrarIntentoFallidoAsync(
                comprobante,
                "La facturación no está configurada: falta el CUIT del comercio.",
                cancellationToken);
            return;
        }

        string cuit = configuracion.CuitEmisor!;

        if (comprobante.Estado == EstadoComprobanteFiscalEnum.Rechazado)
        {
            // FE-17: un rechazo cierto no emitió nada, así que se rearma con los datos actuales del cliente. Si el
            // dominio lo rechaza, el comprobante sigue Rechazado y la excepción la resuelve quien llamó.
            await RearmarAsync(comprobante, configuracion, cancellationToken);
        }

        if (comprobante.Estado == EstadoComprobanteFiscalEnum.Incierto)
        {
            await ConciliarAsync(comprobante, cuit, permitirReenvio: true, cancellationToken);
            return;
        }

        // Pendiente de emisión: sin número, es seguro que no se emitió.
        if (!await TalonarioLimpioAsync(comprobante, cuit, cancellationToken))
        {
            await RegistrarIntentoFallidoAsync(
                comprobante,
                "El talonario tiene comprobantes sin conciliar: se reintentará cuando se resuelvan.",
                cancellationToken);
            return;
        }

        var ultimo = await _arca.ObtenerUltimoAutorizadoAsync(
            cuit,
            comprobante.PuntoVenta,
            comprobante.TipoComprobante,
            cancellationToken);

        if (!ultimo.Exitoso || ultimo.Numero is not int ultimoNumero)
        {
            await RegistrarIntentoFallidoAsync(
                comprobante,
                Motivo(ultimo.Motivo, "No se pudo consultar el último número autorizado a ARCA."),
                cancellationToken);
            return;
        }

        // Registro de intención (FE-12): el número queda guardado ANTES de enviar. El índice único de la base impide
        // que dos comprobantes reserven el mismo número.
        int numero = ultimoNumero + 1;
        comprobante.ReservarNumero(numero, AhoraUtc());
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (RestriccionDeUnicidadException)
        {
            // Otro proceso reservó el mismo número. La Unit of Work ya descartó los cambios: se relee y se difiere.
            var recargado = await CargarAsync(comprobante.Id, cancellationToken) ?? comprobante;
            await RegistrarIntentoFallidoAsync(
                recargado,
                "Otro proceso reservó el mismo número; se reintentará.",
                cancellationToken);
            return;
        }

        await SolicitarYAplicarAsync(comprobante, cuit, numero, cancellationToken);
    }

    /// <summary>
    /// Rearma un comprobante rechazado con los datos actuales: el cliente de la venta (si sigue activo) y el tipo que
    /// corresponde a la condición del comercio. Un cliente dado de baja se factura como consumidor final.
    /// </summary>
    private async Task RearmarAsync(
        ComprobanteFiscal comprobante,
        ConfiguracionComercial configuracion,
        CancellationToken cancellationToken)
    {
        var documento = await ObtenerDocumentoAsync(comprobante, cancellationToken);

        // El receptor de una liquidación es siempre el cliente de la cuenta (LQ-19), aunque esté dado de baja.
        Cliente? cliente = documento.IdCliente is int idCliente
            ? await _clientes.GetByIdAsync(idCliente, includeDeleted: comprobante.IdLiquidacion is not null, cancellationToken)
            : null;

        var receptor = cliente is null ? ReceptorFiscal.ConsumidorFinalAnonimo() : ReceptorFiscal.Desde(cliente);
        var tipo = ReglasComprobanteFiscal.DeterminarTipo(configuracion.CondicionFiscalEmisor, receptor.CondicionIva);

        comprobante.Rearmar(tipo, receptor);
    }

    /// <summary>
    /// Talonario limpio (FE-13): concilia, del más antiguo al más nuevo, los otros comprobantes inciertos del mismo
    /// punto de venta y tipo. Devuelve falso si alguno sigue incierto.
    /// </summary>
    private async Task<bool> TalonarioLimpioAsync(
        ComprobanteFiscal comprobante,
        string cuit,
        CancellationToken cancellationToken)
    {
        int idPropio = comprobante.Id;
        int puntoVenta = comprobante.PuntoVenta;
        var tipo = comprobante.TipoComprobante;

        var inciertos = (await _comprobantes.FindAsync(
                c => c.PuntoVenta == puntoVenta
                    && c.TipoComprobante == tipo
                    && c.Estado == EstadoComprobanteFiscalEnum.Incierto
                    && c.Id != idPropio,
                cancellationToken))
            .OrderBy(c => c.NumeroComprobante)
            .ToList();

        foreach (var incierto in inciertos)
        {
            await ConciliarAsync(incierto, cuit, permitirReenvio: true, cancellationToken);
            if (incierto.Estado == EstadoComprobanteFiscalEnum.Incierto)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Pide el CAE del número ya reservado y aplica el resultado al comprobante (FE-14, sección 6.2). Siempre guarda.
    /// </summary>
    private async Task SolicitarYAplicarAsync(
        ComprobanteFiscal comprobante,
        string cuit,
        int numero,
        CancellationToken cancellationToken)
    {
        var solicitud = await ArmarSolicitudAsync(comprobante, cuit, numero, cancellationToken);
        var respuesta = await _arca.SolicitarCaeAsync(solicitud, cancellationToken);

        switch (respuesta.Resultado)
        {
            case ResultadoSolicitudFiscalEnum.Autorizado:
                await AplicarAutorizacionAsync(comprobante, respuesta, solicitud, cancellationToken);
                break;

            case ResultadoSolicitudFiscalEnum.Rechazado:
                comprobante.Rechazar(Motivo(respuesta.Motivo, "ARCA rechazó el comprobante."), AhoraUtc());
                await _unitOfWork.SaveChangesAsync(CancellationToken.None);
                break;

            case ResultadoSolicitudFiscalEnum.NumeroOcupado:
                // FE-14: el 10016 no es un rechazo. Quizá otro proceso autorizó este número para esta misma venta.
                // Se consulta una sola vez; si no existe, no se reenvía, para no entrar en un bucle.
                var conciliacion = await ConciliarAsync(comprobante, cuit, permitirReenvio: false, cancellationToken);
                if (conciliacion == ResultadoConciliacion.NoExiste)
                {
                    await RegistrarIntentoFallidoAsync(
                        comprobante,
                        $"ARCA informó que el número {numero} no es el próximo a autorizar, pero tampoco figura " +
                        "autorizado: se reintentará.",
                        cancellationToken);
                }

                break;

            case ResultadoSolicitudFiscalEnum.NoEnviado:
                comprobante.LiberarNumero(
                    Motivo(respuesta.Motivo, "No se pudo conectar con el servicio fiscal."),
                    AhoraUtc());
                await _unitOfWork.SaveChangesAsync(CancellationToken.None);
                break;

            default:
                await RegistrarIntentoFallidoAsync(
                    comprobante,
                    Motivo(respuesta.Motivo, "No se pudo confirmar la respuesta de ARCA."),
                    cancellationToken);
                break;
        }
    }

    private async Task AplicarAutorizacionAsync(
        ComprobanteFiscal comprobante,
        RespuestaCaeDto respuesta,
        SolicitudCaeDto solicitud,
        CancellationToken cancellationToken)
    {
        // Una autorización con otro número, o sin un CAE utilizable, no se puede asumir propia: queda incierta y se
        // concilia consultando el número reservado.
        if (respuesta.NumeroComprobante is int devuelto && devuelto != solicitud.Numero)
        {
            await RegistrarIntentoFallidoAsync(
                comprobante,
                $"Anomalía: ARCA respondió con el número {devuelto} y se había reservado el {solicitud.Numero}. " +
                "Revíselo en el portal de ARCA.",
                cancellationToken);
            return;
        }

        if (!EsCaeUtilizable(respuesta.Cae) || respuesta.FechaVtoCae is not DateOnly vencimiento)
        {
            await RegistrarIntentoFallidoAsync(
                comprobante,
                "Anomalía: ARCA autorizó el comprobante pero la respuesta no trae un CAE y un vencimiento válidos.",
                cancellationToken);
            return;
        }

        comprobante.Autorizar(respuesta.Cae!, vencimiento, solicitud.FechaComprobante, AhoraUtc());

        // FE-35: el CAE ya está en nuestras manos; guardarlo no depende del presupuesto de tiempo del cobro.
        await _unitOfWork.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>
    /// Concilia un comprobante <c>Incierto</c> con ARCA consultando su número (sección 8.2). Con
    /// <paramref name="permitirReenvio"/>, un número inexistente se reenvía con los mismos datos (FE-17); sin él, se
    /// informa <see cref="ResultadoConciliacion.NoExiste"/> y el llamador decide.
    /// </summary>
    private async Task<ResultadoConciliacion> ConciliarAsync(
        ComprobanteFiscal comprobante,
        string cuit,
        bool permitirReenvio,
        CancellationToken cancellationToken)
    {
        int numero = comprobante.NumeroComprobante
            ?? throw new InvalidOperationException("Un comprobante incierto siempre tiene número reservado.");

        var consulta = await _arca.ConsultarComprobanteAsync(
            cuit,
            comprobante.PuntoVenta,
            comprobante.TipoComprobante,
            numero,
            cancellationToken);

        switch (consulta.Resultado)
        {
            case ResultadoConsultaComprobanteEnum.Existe:
                return await AplicarComprobanteExistenteAsync(comprobante, consulta, numero, cancellationToken);

            case ResultadoConsultaComprobanteEnum.NoExiste:
                if (!permitirReenvio)
                {
                    return ResultadoConciliacion.NoExiste;
                }

                // El número es de esta venta y no se usó: se reenvía el MISMO número con datos idénticos (FE-17). Si
                // ARCA contesta 10016, SolicitarYAplicar concilia una vez más pero sin reenviar.
                await SolicitarYAplicarAsync(comprobante, cuit, numero, cancellationToken);
                return comprobante.Estado == EstadoComprobanteFiscalEnum.Incierto
                    ? ResultadoConciliacion.SigueIncierto
                    : ResultadoConciliacion.Resuelta;

            default:
                await RegistrarIntentoFallidoAsync(
                    comprobante,
                    Motivo(consulta.Motivo, "No se pudo consultar el comprobante a ARCA."),
                    cancellationToken);
                return ResultadoConciliacion.SigueIncierto;
        }
    }

    private async Task<ResultadoConciliacion> AplicarComprobanteExistenteAsync(
        ComprobanteFiscal comprobante,
        ResultadoConsultaComprobanteDto consulta,
        int numero,
        CancellationToken cancellationToken)
    {
        // La coincidencia de importe y documento no identifica al dueño del número (lo hace el índice único): es un
        // control de cordura contra un número emitido a mano desde el portal de ARCA.
        bool importeCoincide = consulta.ImporteTotal == comprobante.ImporteTotal;
        bool documentoCoincide = consulta.NumeroDocumentoReceptor is null
            || comprobante.Receptor.NumeroDocumento is null
            || consulta.NumeroDocumentoReceptor == comprobante.Receptor.NumeroDocumento;

        if (!importeCoincide || !documentoCoincide || !EsCaeUtilizable(consulta.Cae) || consulta.FechaVtoCae is null)
        {
            string importeArca = consulta.ImporteTotal?.ToString("N2", Cultura) ?? "desconocido";
            string importePropio = comprobante.ImporteTotal.ToString("N2", Cultura);
            await RegistrarIntentoFallidoAsync(
                comprobante,
                $"Anomalía: el número {numero} está autorizado en ARCA con otros datos (importe {importeArca} en " +
                $"ARCA y {importePropio} en el comprobante). Revíselo en el portal de ARCA.",
                cancellationToken);
            return ResultadoConciliacion.SigueIncierto;
        }

        var fecha = consulta.FechaComprobante ?? Hoy();
        comprobante.Autorizar(consulta.Cae!, consulta.FechaVtoCae.Value, fecha, AhoraUtc());

        // FE-35: mismo criterio que al autorizar: el CAE consultado no puede perderse por una cancelación.
        await _unitOfWork.SaveChangesAsync(CancellationToken.None);
        return ResultadoConciliacion.Resuelta;
    }

    private async Task<SolicitudCaeDto> ArmarSolicitudAsync(
        ComprobanteFiscal comprobante,
        string cuit,
        int numero,
        CancellationToken cancellationToken)
    {
        var documento = await ObtenerDocumentoAsync(comprobante, cancellationToken);

        // Los artículos dados de baja también cuentan: la venta ya los incluyó (FE-19, FE-28).
        var idsArticulos = documento.Renglones.Select(d => d.IdArticulo).Distinct().ToList();
        var articulos = await _articulos.FindAsync(a => idsArticulos.Contains(a.Id), includeDeleted: true, cancellationToken);

        return new SolicitudCaeDto
        {
            CuitEmisor = cuit,
            TipoComprobante = comprobante.TipoComprobante,
            PuntoVenta = comprobante.PuntoVenta,
            Numero = numero,
            FechaComprobante = Hoy(),
            IncluyeServicios = articulos.Any(a => a.EsServicio),
            Receptor = comprobante.Receptor,
            Desglose = documento.CalcularDesglose(comprobante.TipoComprobante)
        };
    }

    /// <summary>
    /// Anota un intento sin conclusión y guarda. Si el estado no lo admite (por ejemplo, un rechazado), no hace nada.
    /// </summary>
    private async Task RegistrarIntentoFallidoAsync(
        ComprobanteFiscal comprobante,
        string motivo,
        CancellationToken cancellationToken)
    {
        if (comprobante.Estado is not (EstadoComprobanteFiscalEnum.PendienteDeEmision or EstadoComprobanteFiscalEnum.Incierto))
        {
            return;
        }

        comprobante.RegistrarIntentoFallido(motivo, AhoraUtc());

        // FE-35: casi siempre se anota después de una respuesta (o falta de ella) de ARCA, con el número ya reservado:
        // el intento se guarda aunque el presupuesto de tiempo haya vencido.
        await _unitOfWork.SaveChangesAsync(CancellationToken.None);
    }

    private async Task<ComprobanteFiscal?> CargarAsync(int id, CancellationToken cancellationToken)
    {
        var encontrados = await _comprobantes.FindAsync(c => c.Id == id, cancellationToken);
        return encontrados.Count > 0 ? encontrados[0] : null;
    }

    private static bool EsCaeUtilizable(string? cae)
    {
        return cae is { Length: ComprobanteFiscal.LongitudCae } && cae.All(char.IsAsciiDigit);
    }

    private static string Motivo(string? informado, string porDefecto)
    {
        return string.IsNullOrWhiteSpace(informado) ? porDefecto : informado;
    }

    /// <summary>Fecha calendario local de hoy (FE-18), tomada del reloj inyectado.</summary>
    private DateOnly Hoy()
    {
        return DateOnly.FromDateTime(_reloj.GetLocalNow().DateTime);
    }

    private DateTime AhoraUtc()
    {
        return _reloj.GetUtcNow().UtcDateTime;
    }

    /// <summary>
    /// Arma los datos fiscales del ticket (FE-22). El IVA contenido se recalcula con <see cref="DesgloseIva"/> sobre las
    /// fotos inmutables de los renglones (FE-07) y con el tipo del comprobante: en la Factura C es cero. Lo comparten
    /// el cobro, la reimpresión y la factura en PDF.
    /// </summary>
    internal static DatosFiscalesTicketDto ArmarDatosFiscalesTicket(
        ComprobanteFiscalDto comprobante,
        ReceptorFiscal receptor,
        string cuitEmisor,
        CondicionFiscalEmisorEnum condicionEmisor,
        DocumentoFacturable documento)
    {
        var desglose = documento.CalcularDesglose(comprobante.TipoComprobante);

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

    /// <summary>Proyección del comprobante a su DTO; la comparte <c>VentaService</c> para armar el ticket.</summary>
    internal static ComprobanteFiscalDto Mapear(ComprobanteFiscal comprobante)
    {
        return new ComprobanteFiscalDto
        {
            IdComprobante = comprobante.Id,
            IdVenta = comprobante.IdVenta,
            IdLiquidacion = comprobante.IdLiquidacion,
            TipoComprobante = comprobante.TipoComprobante,
            PuntoVenta = comprobante.PuntoVenta,
            NumeroComprobante = comprobante.NumeroComprobante,
            Estado = comprobante.Estado,
            Cae = comprobante.Cae,
            FechaVtoCae = comprobante.FechaVtoCae,
            FechaComprobante = comprobante.FechaComprobante,
            ImporteTotal = comprobante.ImporteTotal,
            MotivoUltimoError = comprobante.MotivoUltimoError,
            CantidadIntentos = comprobante.CantidadIntentos,
            FechaUltimoIntento = comprobante.FechaUltimoIntento
        };
    }
}
