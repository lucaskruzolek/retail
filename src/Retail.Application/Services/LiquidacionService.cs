using FluentValidation;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.DTOs.Liquidaciones;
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
/// Caso de uso de la liquidación de cuenta corriente (Módulo 5.10, RF-39). El cálculo vive en el dominio
/// (<see cref="ReglasLiquidacion"/>); acá se coordinan la cuenta, la caja, la transacción y la factura única.
/// </summary>
public class LiquidacionService : ILiquidacionService
{
    private readonly ILiquidacionQueryService _consultas;
    private readonly IRepository<LiquidacionCuentaCorriente> _liquidaciones;
    private readonly IRepository<Venta> _ventas;
    private readonly IRepository<Cliente> _clientes;
    private readonly IRepository<TurnoCaja> _turnos;
    private readonly IRepository<Terminal> _terminales;
    private readonly IRepository<ConfiguracionComercial> _configuraciones;
    private readonly IRepository<ComprobanteFiscal> _comprobantes;
    private readonly IBloqueoCuentaCorriente _bloqueo;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IFiscalService _fiscal;
    private readonly ITicketPrinterService _impresora;
    private readonly IValidator<LiquidarCuentaDto> _validador;
    private readonly PresupuestoEmisionFiscal _presupuestoEmision;
    private readonly TimeProvider _reloj;

    public LiquidacionService(
        ILiquidacionQueryService consultas,
        IRepository<LiquidacionCuentaCorriente> liquidaciones,
        IRepository<Venta> ventas,
        IRepository<Cliente> clientes,
        IRepository<TurnoCaja> turnos,
        IRepository<Terminal> terminales,
        IRepository<ConfiguracionComercial> configuraciones,
        IRepository<ComprobanteFiscal> comprobantes,
        IBloqueoCuentaCorriente bloqueo,
        IUnitOfWork unitOfWork,
        IFiscalService fiscal,
        ITicketPrinterService impresora,
        IValidator<LiquidarCuentaDto> validador,
        PresupuestoEmisionFiscal presupuestoEmision,
        TimeProvider reloj)
    {
        _consultas = consultas ?? throw new ArgumentNullException(nameof(consultas));
        _liquidaciones = liquidaciones ?? throw new ArgumentNullException(nameof(liquidaciones));
        _ventas = ventas ?? throw new ArgumentNullException(nameof(ventas));
        _clientes = clientes ?? throw new ArgumentNullException(nameof(clientes));
        _turnos = turnos ?? throw new ArgumentNullException(nameof(turnos));
        _terminales = terminales ?? throw new ArgumentNullException(nameof(terminales));
        _configuraciones = configuraciones ?? throw new ArgumentNullException(nameof(configuraciones));
        _comprobantes = comprobantes ?? throw new ArgumentNullException(nameof(comprobantes));
        _bloqueo = bloqueo ?? throw new ArgumentNullException(nameof(bloqueo));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _fiscal = fiscal ?? throw new ArgumentNullException(nameof(fiscal));
        _impresora = impresora ?? throw new ArgumentNullException(nameof(impresora));
        _validador = validador ?? throw new ArgumentNullException(nameof(validador));
        _presupuestoEmision = presupuestoEmision ?? throw new ArgumentNullException(nameof(presupuestoEmision));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    public async Task<CuentaPendienteDto> ObtenerPendientesAsync(int idCliente, CancellationToken cancellationToken = default)
    {
        try
        {
            var cliente = await _clientes.GetByIdAsync(idCliente, cancellationToken) ?? throw ClienteInexistente(idCliente);
            var pendientes = await _consultas.ObtenerPendientesAsync(idCliente, cancellationToken);
            var configuracion = await _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken);
            bool puedeFacturar = configuracion is { TieneDatosFiscales: true };

            return new CuentaPendienteDto
            {
                IdCliente = cliente.Id,
                ClienteNombre = cliente.RazonSocialONombre,
                Saldo = cliente.SaldoCuentaCorriente,
                ACuenta = CalcularACuenta(pendientes, cliente),
                Ventas = pendientes.Select(MapearPendiente).ToList(),
                PuedeFacturar = puedeFacturar,
                SugerirFacturar = puedeFacturar && configuracion!.PoliticaFacturacion != PoliticaFacturacionEnum.Manual
            };
        }
        finally
        {
            _unitOfWork.DescartarCambios();
        }
    }

    public async Task<LiquidacionDto> LiquidarAsync(LiquidarCuentaDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        await _validador.ValidateAndThrowAsync(dto, cancellationToken);

        LiquidacionCuentaCorriente liquidacion;
        Cliente cliente;
        PreparacionFiscal.Datos? datosFiscales;
        ComprobanteFiscal? comprobante;
        try
        {
            // El bloqueo se libera antes de emitir: ARCA puede tardar segundos y la cuenta ya quedó guardada.
            await using var bloqueo = await _bloqueo.AdquirirAsync(dto.IdCliente, cancellationToken);

            var turno = await ObtenerTurnoAsync(dto, cancellationToken);
            cliente = await _clientes.GetByIdAsync(dto.IdCliente, cancellationToken) ?? throw ClienteInexistente(dto.IdCliente);
            liquidacion = await CalcularLiquidacionAsync(dto, cliente, cancellationToken);

            // Las validaciones fiscales van antes de cobrar (FE-10, FE-20, FE-21).
            datosFiscales = dto.Facturar
                ? await PreparacionFiscal.PrepararAsync(
                    _configuraciones, _terminales, liquidacion.TotalFacturable, turno.IdTerminal, cliente, cancellationToken)
                : null;

            // Se fuerza la escritura del cliente aunque su saldo no cambie (todo pagado a cuenta): así su rowversion
            // detecta una venta o una cobranza de otra terminal.
            await _clientes.UpdateAsync(cliente, cancellationToken);
            cliente.AplicarAjusteLiquidacion(liquidacion.Ajuste);

            if (liquidacion.ImporteACobrar > 0m)
            {
                liquidacion.AsociarCobranza(cliente.RegistrarCobranza(
                    dto.IdTurno, dto.IdUsuario, liquidacion.ImporteACobrar, dto.MedioPago, dto.Referencia));
                turno.ImputarCobranza(liquidacion.ImporteACobrar, dto.MedioPago);
            }

            var ids = dto.IdsVentas.ToList();
            foreach (var venta in await _ventas.FindAsync(v => ids.Contains(v.Id), cancellationToken))
            {
                venta.CancelarCuentaCorriente(liquidacion.FechaHora);
            }

            await _liquidaciones.AddAsync(liquidacion, cancellationToken);
            comprobante = await GuardarAsync(liquidacion, datosFiscales, dto, cancellationToken);
        }
        finally
        {
            // Una operación, una unidad de trabajo (D-15): si algo falló, nada queda para guardarse con la próxima.
            _unitOfWork.DescartarCambios();
        }

        DatosFiscalesTicketDto? datosTicket = null;
        if (datosFiscales is not null && comprobante is not null)
        {
            var emitido = await EmisionFiscalAcotada.EmitirSinFallarAsync(
                token => _fiscal.EmitirPorLiquidacionAsync(liquidacion.Id, token),
                token => _fiscal.ObtenerPorLiquidacionAsync(liquidacion.Id, token),
                FiscalService.Mapear(comprobante),
                _presupuestoEmision,
                _reloj,
                cancellationToken);
            datosTicket = FiscalService.ArmarDatosFiscalesTicket(
                emitido,
                datosFiscales.Receptor,
                datosFiscales.CuitEmisor,
                datosFiscales.CondicionFiscalEmisor,
                DocumentoFacturable.Desde(liquidacion));
        }

        var resultado = Mapear(liquidacion, cliente.RazonSocialONombre, datosTicket);

        if (dto.Imprimir)
        {
            try
            {
                await _impresora.ImprimirLiquidacionAsync(resultado, cancellationToken);
            }
            catch
            {
                // El cobro ya está confirmado: una falla de la impresora no debe llevar a cobrar de nuevo.
            }
        }

        return resultado;
    }

    public Task<IReadOnlyList<LiquidacionFilaDto>> ListarAsync(int idCliente, CancellationToken cancellationToken = default)
    {
        return _consultas.ListarAsync(idCliente, cancellationToken);
    }

    public async Task ReimprimirAsync(int idLiquidacion, CancellationToken cancellationToken = default)
    {
        LiquidacionDto dto;
        try
        {
            var liquidacion = await _liquidaciones.GetByIdWithIncludesAsync(
                    idLiquidacion, cancellationToken, l => l.Ventas, l => l.Renglones, l => l.Cobranza!)
                ?? throw new DomainException($"No se encontró la liquidación {idLiquidacion}.");
            var cliente = await _clientes.GetByIdAsync(liquidacion.IdCliente, includeDeleted: true, cancellationToken);

            dto = Mapear(
                liquidacion,
                cliente?.RazonSocialONombre ?? $"Cliente {liquidacion.IdCliente}",
                await ArmarDatosFiscalesAsync(liquidacion, cancellationToken));
        }
        finally
        {
            _unitOfWork.DescartarCambios();
        }

        // Acá la falla de la impresora sí se informa: quien reimprime pidió el ticket.
        await _impresora.ImprimirLiquidacionAsync(dto, cancellationToken);
    }

    private async Task<TurnoCaja> ObtenerTurnoAsync(LiquidarCuentaDto dto, CancellationToken cancellationToken)
    {
        var turno = await _turnos.GetByIdAsync(dto.IdTurno, cancellationToken);
        if (turno is null || turno.Estado != EstadoTurnoEnum.Abierto)
        {
            throw new CajaCerradaException();
        }

        // Solo el dueño del turno cobra sobre él (MT-14).
        return turno.EsDe(dto.IdUsuario)
            ? turno
            : throw new TurnoAjenoException(MensajesDeTurno.TurnoAjeno(turno.Usuario?.NombreCompleto));
    }

    /// <summary>
    /// Recalcula con los datos de este momento y exige que coincida con lo que vio el operador (LQ-12). No modifica nada.
    /// </summary>
    private async Task<LiquidacionCuentaCorriente> CalcularLiquidacionAsync(
        LiquidarCuentaDto dto,
        Cliente cliente,
        CancellationToken cancellationToken)
    {
        var pendientes = await _consultas.ObtenerPendientesAsync(dto.IdCliente, cancellationToken);
        var elegidas = pendientes.Where(v => dto.IdsVentas.Contains(v.IdVenta)).ToList();
        if (elegidas.Count != dto.IdsVentas.Count)
        {
            throw VentaYaCancelada();
        }

        var liquidacion = LiquidacionCuentaCorriente.Registrar(
            dto.IdCliente,
            dto.IdTurno,
            dto.IdUsuario,
            dto.ModoPrecio,
            elegidas,
            CalcularACuenta(pendientes, cliente),
            _reloj.GetUtcNow().UtcDateTime);

        if (liquidacion.Total != dto.TotalVisto || liquidacion.ImporteACobrar != dto.ACobrarVisto)
        {
            throw new DomainException(
                $"Los importes cambiaron mientras se preparaba la liquidación: ahora el total es {liquidacion.Total:C} y hay que cobrar {liquidacion.ImporteACobrar:C}. Revíselos y vuelva a confirmar.");
        }

        return liquidacion;
    }

    /// <summary>
    /// Guarda todo en una transacción. Con factura son dos guardados, porque el comprobante necesita el identificador de
    /// la liquidación: el mismo patrón que la venta con comprobante (FE-33).
    /// </summary>
    private async Task<ComprobanteFiscal?> GuardarAsync(
        LiquidacionCuentaCorriente liquidacion,
        PreparacionFiscal.Datos? datosFiscales,
        LiquidarCuentaDto dto,
        CancellationToken cancellationToken)
    {
        try
        {
            if (datosFiscales is null)
            {
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                return null;
            }

            await _unitOfWork.BeginTransactionAsync(cancellationToken);
            try
            {
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                var comprobante = ComprobanteFiscal.CrearParaLiquidacion(
                    liquidacion.Id, datosFiscales.Tipo, datosFiscales.PuntoVenta, datosFiscales.Receptor, liquidacion.TotalFacturable);
                await _comprobantes.AddAsync(comprobante, cancellationToken);
                await _unitOfWork.CommitTransactionAsync(cancellationToken);
                return comprobante;
            }
            catch
            {
                await _unitOfWork.RollbackTransactionAsync(CancellationToken.None);
                throw;
            }
        }
        catch (RestriccionDeUnicidadException)
        {
            throw VentaYaCancelada();
        }
        catch (ConflictoDeConcurrenciaException ex)
        {
            _unitOfWork.DescartarCambios();
            var turno = await _turnos.GetByIdAsync(dto.IdTurno, cancellationToken);
            if (turno is null || turno.Estado != EstadoTurnoEnum.Abierto)
            {
                throw new CajaCerradaException(
                    "Su turno de caja fue cerrado desde otra terminal. La liquidación no se registró.", ex);
            }

            throw new ConflictoDeConcurrenciaException(
                "La cuenta del cliente cambió en otra terminal mientras se liquidaba. Revise los importes y vuelva a intentarlo.", ex);
        }
    }

    private async Task<DatosFiscalesTicketDto?> ArmarDatosFiscalesAsync(
        LiquidacionCuentaCorriente liquidacion,
        CancellationToken cancellationToken)
    {
        int id = liquidacion.Id;
        var comprobantes = await _comprobantes.FindAsync(c => c.IdLiquidacion == id, cancellationToken);
        var configuracion = await _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken);
        if (comprobantes.Count == 0 || configuracion is null || !configuracion.TieneDatosFiscales)
        {
            return null;
        }

        return FiscalService.ArmarDatosFiscalesTicket(
            FiscalService.Mapear(comprobantes[0]),
            comprobantes[0].Receptor,
            configuracion.CuitEmisor!,
            configuracion.CondicionFiscalEmisor,
            DocumentoFacturable.Desde(liquidacion));
    }

    private static decimal CalcularACuenta(IReadOnlyList<VentaALiquidar> pendientes, Cliente cliente)
    {
        return ReglasLiquidacion.CalcularACuenta(pendientes.Sum(v => v.ImporteCuentaCorriente), cliente.SaldoCuentaCorriente);
    }

    private static DomainException ClienteInexistente(int idCliente)
    {
        return new DomainException($"No se encontró ningún cliente activo con el identificador {idCliente}.");
    }

    private static DomainException VentaYaCancelada()
    {
        return new DomainException("Alguna de las ventas elegidas ya no está pendiente. Vuelva a abrir la cuenta para ver las que faltan.");
    }

    private static VentaPendienteDto MapearPendiente(VentaALiquidar venta)
    {
        return new VentaPendienteDto
        {
            IdVenta = venta.IdVenta,
            FechaHora = venta.FechaHora,
            ImporteOriginal = venta.ImporteCuentaCorriente,
            ImporteActualizado = ReglasLiquidacion.CalcularImporte(venta, ModoPrecioLiquidacionEnum.Actualizado),
            SoloCobro = venta.SoloCobro,
            TieneComprobante = venta.TieneComprobante,
            Articulos = venta.Articulos
                .Select(a => new ArticuloPendienteDto
                {
                    Descripcion = a.Descripcion,
                    Cantidad = a.Cantidad,
                    PrecioOriginal = a.PrecioOriginal,
                    PrecioDeHoy = a.PrecioDeHoy
                })
                .ToList()
        };
    }

    private static LiquidacionDto Mapear(
        LiquidacionCuentaCorriente liquidacion,
        string clienteNombre,
        DatosFiscalesTicketDto? datosFiscales)
    {
        return new LiquidacionDto
        {
            IdLiquidacion = liquidacion.Id,
            IdCliente = liquidacion.IdCliente,
            ClienteNombre = clienteNombre,
            FechaHora = liquidacion.FechaHora,
            IdTurno = liquidacion.IdTurno,
            IdUsuario = liquidacion.IdUsuario,
            ModoPrecio = liquidacion.ModoPrecio,
            Ventas = liquidacion.Ventas
                .Select(v => new VentaLiquidadaDto { IdVenta = v.IdVenta, SoloCobro = v.SoloCobro, ImporteLiquidado = v.ImporteLiquidado })
                .ToList(),
            Renglones = DocumentoFacturable.Desde(liquidacion).MapearRenglones(),
            TotalOriginal = liquidacion.TotalOriginal,
            Total = liquidacion.Total,
            TotalFacturable = liquidacion.TotalFacturable,
            ACuentaAplicado = liquidacion.ACuentaAplicado,
            Cobrado = liquidacion.ImporteACobrar,
            MedioPago = liquidacion.Cobranza?.MedioPago,
            Referencia = liquidacion.Cobranza?.Referencia,
            DatosFiscales = datosFiscales
        };
    }
}
