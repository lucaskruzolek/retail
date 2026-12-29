using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Retail.Application.DTOs.Caja;
using Retail.Application.DTOs.Clientes;
using Retail.Application.DTOs.Common;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.DTOs.Liquidaciones;
using Retail.Application.DTOs.Listas;
using Retail.Application.DTOs.Presupuestos;
using Retail.Application.DTOs.Ventas;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Domain.Enums;
using Retail.Infrastructure.ExternalServices.ArcaSdk;

namespace Retail.Infrastructure.Hardware;

/// <summary>
/// Implementación de depuración y desarrollo para el despacho de tickets térmicos hacia consola y archivos de texto plano.
/// Cumple con la Ley 6 de AGENTS.md aislando el hardware físico de mostrador.
/// </summary>
public partial class FileDebugTicketPrinterService : ITicketPrinterService
{
    private static readonly CultureInfo CulturaArgentina = CultureInfo.GetCultureInfo("es-AR");
    private readonly TicketPrinterOptions _options;
    private readonly ILogger<FileDebugTicketPrinterService> _logger;

    public string? UltimoArchivoGenerado { get; private set; }

    public string? UltimoContenidoGenerado { get; private set; }

    public FileDebugTicketPrinterService(
        IOptions<TicketPrinterOptions> options,
        ILogger<FileDebugTicketPrinterService> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task ImprimirTicketVentaAsync(VentaResponseDto venta, CancellationToken cancellationToken = default)
    {
        var sb = new StringBuilder();
        int ancho = _options.AnchoCaracteres;

        // Con la factura autorizada, el encabezado lo arma el bloque fiscal (FE-03, FE-22); en cualquier otro caso es el
        // encabezado común, con el título "TICKET DE VENTA".
        var fiscal = venta.DatosFiscales;
        bool esFactura = fiscal is { Comprobante.Estado: EstadoComprobanteFiscalEnum.Autorizado };

        if (esFactura)
        {
            AgregarEncabezadoFiscal(sb, ancho, fiscal!);
        }
        else
        {
            AgregarEncabezadoComercio(sb, ancho);
            sb.AppendLine(CulturaArgentina, $"{CentrarTexto("TICKET DE VENTA", ancho)}");
            sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");
        }

        sb.AppendLine(CulturaArgentina, $"Comprobante: #{venta.IdVenta:D8}");
        sb.AppendLine(CulturaArgentina, $"Fecha/Hora:  {venta.FechaHora:dd/MM/yyyy HH:mm:ss}");
        sb.AppendLine(CulturaArgentina, $"Turno Caja:  #{venta.IdTurno} | Cajero: #{venta.IdUsuario}");
        sb.AppendLine(CulturaArgentina, $"Cliente:     {venta.ClienteNombre ?? "Consumidor Final"}");

        if (esFactura)
        {
            AgregarDatosReceptor(sb, fiscal!);
        }

        if (venta.IdPresupuestoOrigen.HasValue)
        {
            sb.AppendLine(CulturaArgentina, $"Presupuesto Origen: #{venta.IdPresupuestoOrigen.Value:D8}");
        }

        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");
        sb.AppendLine(CulturaArgentina, $"{AlinearTresColumnas("CANT", "DESCRIPCIÓN", "SUBTOTAL", ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");

        foreach (var item in venta.Items)
        {
            string lineaItem = $"{item.Cantidad} x {FormatearMoneda(item.PrecioUnitario)}";
            sb.AppendLine(CulturaArgentina, $"{TruncarTexto(item.Descripcion, ancho)}");
            sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos($"  {lineaItem}", FormatearMoneda(item.Cantidad * item.PrecioUnitario), ancho)}");
            AgregarDescuentoDeLinea(sb, ancho, item.Descuento, item.MontoDescuento);
        }

        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");
        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("SUBTOTAL:", FormatearMoneda(venta.Subtotal), ancho)}");

        if (venta.Descuento > 0)
        {
            sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("DESCUENTO:", $"-{FormatearMoneda(venta.Descuento)}", ancho)}");
        }

        // Factura A: el IVA se discrimina. La impresora no recalcula el desglose (es una regla del dominio): toma el neto
        // gravado, el IVA y el exento ya calculados por Aplicación con DesgloseIva.
        if (esFactura && fiscal!.Comprobante.TipoComprobante == TipoComprobanteFiscalEnum.FacturaA)
        {
            AgregarDesgloseFacturaA(sb, ancho, fiscal);
        }

        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("TOTAL:", FormatearMoneda(venta.Total), ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");

        sb.AppendLine(CulturaArgentina, $"FORMAS DE PAGO:");
        foreach (var pago in venta.Pagos)
        {
            string descPago = pago.MedioPago.ToString();
            if (!string.IsNullOrWhiteSpace(pago.ReferenciaPago))
            {
                descPago += $" ({pago.ReferenciaPago})";
            }

            sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos($" - {descPago}:", FormatearMoneda(pago.Monto), ancho)}");

            if (pago.Vuelto.HasValue && pago.Vuelto.Value > 0)
            {
                sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("   (VUELTO ENTREGADO):", FormatearMoneda(pago.Vuelto.Value), ancho)}");
            }
        }

        sb.AppendLine(CulturaArgentina, $"{Separador('=', ancho)}");

        if (esFactura)
        {
            AgregarPieFiscal(sb, ancho, fiscal!);
        }
        else if (fiscal is not null)
        {
            // Contingencia (FE-22): hay comprobante, pero todavía sin CAE. La venta está confirmada y el ticket es un
            // documento interno hasta que se emita la factura.
            sb.AppendLine(CulturaArgentina, $"{CentrarTexto("* COMPROBANTE NO VÁLIDO COMO FACTURA *", ancho)}");
            AgregarCentrado(sb, "La factura se emitirá cuando se restablezca el servicio fiscal", ancho);
            sb.AppendLine(CulturaArgentina, $"{Separador('=', ancho)}");
        }
        else
        {
            sb.AppendLine(CulturaArgentina, $"{CentrarTexto("* COMPROBANTE NO FISCAL *", ancho)}");
            sb.AppendLine(CulturaArgentina, $"{CentrarTexto("DOCUMENTO INTERNO DE VENTA", ancho)}");
            sb.AppendLine(CulturaArgentina, $"{Separador('=', ancho)}");
        }

        string nombreArchivo = $"ticket_venta_{venta.IdVenta}_{DateTime.Now:yyyyMMdd_HHmmssfff}.txt";
        await GuardarYEmitirAsync(nombreArchivo, sb.ToString(), cancellationToken);
    }

    public async Task ImprimirReciboCobranzaAsync(CobranzaResultadoDto cobranza, CancellationToken cancellationToken = default)
    {
        var sb = new StringBuilder();
        int ancho = _options.AnchoCaracteres;

        AgregarEncabezadoComercio(sb, ancho);
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto("RECIBO OFICIAL DE COBRANZA", ancho)}");
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto("(CUENTA CORRIENTE - ORIGINAL)", ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");
        sb.AppendLine(CulturaArgentina, $"Recibo Nro:  #{cobranza.IdCobranza:D8}");
        sb.AppendLine(CulturaArgentina, $"Fecha/Hora:  {cobranza.FechaHora:dd/MM/yyyy HH:mm:ss}");
        sb.AppendLine(CulturaArgentina, $"Cliente:     {cobranza.ClienteNombre} (ID #{cobranza.IdCliente})");
        sb.AppendLine(CulturaArgentina, $"Medio Pago:  {cobranza.MedioPago}");

        if (!string.IsNullOrWhiteSpace(cobranza.Referencia))
        {
            sb.AppendLine(CulturaArgentina, $"Referencia:  {cobranza.Referencia}");
        }

        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");
        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("SALDO ANTERIOR:", FormatearMoneda(cobranza.SaldoAnterior), ancho)}");
        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("MONTO ABONADO:", FormatearMoneda(cobranza.MontoAbonado), ancho)}");
        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("NUEVO SALDO DEUDOR:", FormatearMoneda(cobranza.NuevoSaldo), ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('=', ancho)}");
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto("Documento cancelatorio no fiscal", ancho)}");
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto("Firma / Sello de Recepción", ancho)}");
        sb.AppendLine();
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto("___________________________________", ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('=', ancho)}");

        string nombreArchivo = $"recibo_cobranza_{cobranza.IdCobranza}_{DateTime.Now:yyyyMMdd_HHmmssfff}.txt";
        await GuardarYEmitirAsync(nombreArchivo, sb.ToString(), cancellationToken);
    }

    public async Task ImprimirLiquidacionAsync(LiquidacionDto liquidacion, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(liquidacion);

        var sb = new StringBuilder();
        int ancho = _options.AnchoCaracteres;
        var fiscal = liquidacion.DatosFiscales;
        bool esFactura = fiscal is { Comprobante.Estado: EstadoComprobanteFiscalEnum.Autorizado };

        if (esFactura)
        {
            AgregarEncabezadoFiscal(sb, ancho, fiscal!);
        }
        else
        {
            AgregarEncabezadoComercio(sb, ancho);
            sb.AppendLine(CulturaArgentina, $"{CentrarTexto("LIQUIDACIÓN DE CUENTA CORRIENTE", ancho)}");
            sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");
        }

        var fechaLocal = DateTime.SpecifyKind(liquidacion.FechaHora, DateTimeKind.Utc).ToLocalTime();
        sb.AppendLine(CulturaArgentina, $"Liquidación: #{liquidacion.IdLiquidacion:D8}");
        sb.AppendLine(CulturaArgentina, $"Fecha/Hora:  {fechaLocal:dd/MM/yyyy HH:mm:ss}");
        sb.AppendLine(CulturaArgentina, $"Turno Caja:  #{liquidacion.IdTurno} | Cajero: #{liquidacion.IdUsuario}");
        sb.AppendLine(CulturaArgentina, $"Cliente:     {liquidacion.ClienteNombre}");

        if (esFactura)
        {
            AgregarDatosReceptor(sb, fiscal!);
        }

        if (liquidacion.Renglones.Count > 0)
        {
            sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");
            sb.AppendLine(CulturaArgentina, $"{AlinearTresColumnas("CANT", "DESCRIPCIÓN", "SUBTOTAL", ancho)}");
            sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");

            foreach (var renglon in liquidacion.Renglones)
            {
                string detalle = $"  {renglon.Cantidad} x {FormatearMoneda(renglon.Precio)}";
                sb.AppendLine(CulturaArgentina, $"{TruncarTexto(renglon.Descripcion, ancho)}");
                sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos(detalle, FormatearMoneda(renglon.Cantidad * renglon.Precio), ancho)}");
                if (renglon.Bonificacion > 0m)
                {
                    sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("  Descuento", $"-{FormatearMoneda(renglon.Bonificacion)}", ancho)}");
                }
            }

            sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");
            if (esFactura && fiscal!.Comprobante.TipoComprobante == TipoComprobanteFiscalEnum.FacturaA)
            {
                AgregarDesgloseFacturaA(sb, ancho, fiscal);
            }

            sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos(esFactura ? "TOTAL:" : "SUBTOTAL:", FormatearMoneda(liquidacion.TotalFacturable), ancho)}");
        }

        if (esFactura)
        {
            sb.AppendLine(CulturaArgentina, $"{Separador('=', ancho)}");
            AgregarPieFiscal(sb, ancho, fiscal!);
        }

        // Lo que sigue es el detalle interno del cobro: qué ventas se cancelan y cómo se pagó.
        sb.AppendLine(CulturaArgentina, $"VENTAS CANCELADAS:");
        foreach (var venta in liquidacion.Ventas)
        {
            string aclaracion = venta.SoloCobro ? " (fuera de fact.)" : string.Empty;
            sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos($" #{venta.IdVenta:D8}{aclaracion}", FormatearMoneda(venta.ImporteLiquidado), ancho)}");
        }

        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");
        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("TOTAL LIQUIDADO:", FormatearMoneda(liquidacion.Total), ancho)}");
        if (liquidacion.ACuentaAplicado > 0m)
        {
            sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("PAGADO A CUENTA:", $"-{FormatearMoneda(liquidacion.ACuentaAplicado)}", ancho)}");
        }

        string medio = liquidacion.MedioPago is MedioPagoEnum medioPago ? $" ({medioPago})" : string.Empty;
        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos($"COBRADO{medio}:", FormatearMoneda(liquidacion.Cobrado), ancho)}");
        if (!string.IsNullOrWhiteSpace(liquidacion.Referencia))
        {
            sb.AppendLine(CulturaArgentina, $"Referencia:  {liquidacion.Referencia}");
        }

        sb.AppendLine(CulturaArgentina, $"{Separador('=', ancho)}");

        if (!esFactura)
        {
            sb.AppendLine(CulturaArgentina, $"{CentrarTexto("* COMPROBANTE NO VÁLIDO COMO FACTURA *", ancho)}");
            if (fiscal is not null)
            {
                AgregarCentrado(sb, "La factura se emitirá cuando se restablezca el servicio fiscal", ancho);
            }

            sb.AppendLine(CulturaArgentina, $"{Separador('=', ancho)}");
        }

        string nombreArchivo = $"liquidacion_{liquidacion.IdLiquidacion}_{DateTime.Now:yyyyMMdd_HHmmssfff}.txt";
        await GuardarYEmitirAsync(nombreArchivo, sb.ToString(), cancellationToken);
    }

    public async Task ImprimirActaArqueoAsync(ResultadoArqueoDto arqueo, CancellationToken cancellationToken = default)
    {
        var sb = new StringBuilder();
        int ancho = _options.AnchoCaracteres;

        AgregarEncabezadoComercio(sb, ancho);
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto("ACTA DE ARQUEO Y CIERRE DE CAJA", ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");
        sb.AppendLine(CulturaArgentina, $"Turno Nro:    #{arqueo.IdTurno:D6}");
        sb.AppendLine(CulturaArgentina, $"Fecha Cierre: {arqueo.FechaCierre:dd/MM/yyyy HH:mm:ss}");
        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");
        sb.AppendLine(CulturaArgentina, $"RESUMEN DE EFECTIVO:");
        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("(+) Saldo Inicial:", FormatearMoneda(arqueo.SaldoInicial), ancho)}");
        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("(+) Ventas Efectivo:", FormatearMoneda(arqueo.TotalVentasEfectivo), ancho)}");
        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("(+) Ingresos Efectivo:", FormatearMoneda(arqueo.TotalIngresosEfectivo), ancho)}");
        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("(-) Egresos Efectivo:", FormatearMoneda(arqueo.TotalEgresosEfectivo), ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");
        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("(=) SALDO TEÓRICO EFECTIVO:", FormatearMoneda(arqueo.SaldoTeoricoEfectivo), ancho)}");
        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("    SALDO DECLARADO:", FormatearMoneda(arqueo.SaldoDeclaradoEfectivo), ancho)}");

        string estadoDiferencia = arqueo.HaySobrante ? "(SOBRANTE)" : arqueo.HayFaltante ? "(FALTANTE)" : "(EXACTO)";
        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos($"    DIFERENCIA {estadoDiferencia}:", FormatearMoneda(arqueo.DiferenciaEfectivo), ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");

        sb.AppendLine(CulturaArgentina, $"OPERACIONES ELECTRÓNICAS (POSNET / QR):");
        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("    Total Cobros Electrónicos:", FormatearMoneda(arqueo.TotalVentasElectronicas), ancho)}");
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto("(Cotejar con cierre de lote POS físico)", ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");

        sb.AppendLine(CulturaArgentina, $"FONDO RESERVADO PRÓXIMO TURNO:");
        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("    Monto Retenido en Gaveta:", FormatearMoneda(arqueo.MontoRetenidoEnCaja), ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('=', ancho)}");
        sb.AppendLine(CulturaArgentina, $"Firma Cajero:    __________________________");
        sb.AppendLine(CulturaArgentina, $"Firma Encargado: __________________________");
        sb.AppendLine(CulturaArgentina, $"{Separador('=', ancho)}");

        string nombreArchivo = $"acta_arqueo_turno_{arqueo.IdTurno}_{DateTime.Now:yyyyMMdd_HHmmssfff}.txt";
        await GuardarYEmitirAsync(nombreArchivo, sb.ToString(), cancellationToken);
    }

    public async Task ImprimirPresupuestoAsync(PresupuestoDto presupuesto, CancellationToken cancellationToken = default)
    {
        var sb = new StringBuilder();
        int ancho = _options.AnchoCaracteres;

        AgregarEncabezadoComercio(sb, ancho);
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto("PRESUPUESTO COMERCIAL", ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");
        sb.AppendLine(CulturaArgentina, $"Presupuesto: #{presupuesto.IdPresupuesto:D8}");
        // FechaEmision es un instante UTC: se pasa a hora local para que un presupuesto emitido después de las 21:00
        // (UTC-3) no salga con la fecha del día siguiente (PS-09).
        var fechaEmisionLocal = DateTime.SpecifyKind(presupuesto.FechaEmision, DateTimeKind.Utc).ToLocalTime();
        sb.AppendLine(CulturaArgentina, $"Fecha Emisión:     {fechaEmisionLocal:dd/MM/yyyy}");
        sb.AppendLine(CulturaArgentina, $"Fecha Vencimiento: {presupuesto.FechaVencimiento:dd/MM/yyyy}");
        sb.AppendLine(CulturaArgentina, $"Operador:          {presupuesto.UsuarioNombre ?? $"ID #{presupuesto.IdUsuario}"}");
        sb.AppendLine(CulturaArgentina, $"Cliente:           {presupuesto.ClienteNombre ?? "Consumidor Final"}");
        sb.AppendLine(CulturaArgentina, $"Estado:            {presupuesto.Estado}");
        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");

        sb.AppendLine(CulturaArgentina, $"{AlinearTresColumnas("CANT", "DESCRIPCIÓN", "SUBTOTAL", ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");

        foreach (var item in presupuesto.Items)
        {
            string lineaItem = $"{item.Cantidad} x {FormatearMoneda(item.PrecioUnitarioPactado)}";
            sb.AppendLine(CulturaArgentina, $"{TruncarTexto(item.Descripcion, ancho)}");
            sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos($"  {lineaItem}", FormatearMoneda(item.Cantidad * item.PrecioUnitarioPactado), ancho)}");
            AgregarDescuentoDeLinea(sb, ancho, item.Descuento, item.MontoDescuento);
        }

        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");
        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("SUBTOTAL:", FormatearMoneda(presupuesto.Subtotal), ancho)}");

        if (presupuesto.Descuento > 0)
        {
            sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("DESCUENTO:", $"-{FormatearMoneda(presupuesto.Descuento)}", ancho)}");
        }

        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("TOTAL PRESUPUESTADO:", FormatearMoneda(presupuesto.Total), ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('=', ancho)}");
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto("* DOCUMENTO NO VÁLIDO COMO FACTURA *", ancho)}");
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto($"Precios pactados válidos hasta el {presupuesto.FechaVencimiento:dd/MM/yyyy}.", ancho)}");
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto("No reserva ni garantiza stock físico.", ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('=', ancho)}");

        string nombreArchivo = $"presupuesto_{presupuesto.IdPresupuesto}_{DateTime.Now:yyyyMMdd_HHmmssfff}.txt";
        await GuardarYEmitirAsync(nombreArchivo, sb.ToString(), cancellationToken);
    }

    public async Task ImprimirListaAsync(ListaDto lista, DateOnly fechaPrecios, CancellationToken cancellationToken = default)
    {
        var sb = new StringBuilder();
        int ancho = _options.AnchoCaracteres;

        AgregarEncabezadoComercio(sb, ancho);
        // A diferencia del título del presupuesto (nota interna), el nombre de la lista sí se imprime (L-11).
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto(lista.Nombre, ancho)}");
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto($"Precios al {fechaPrecios:dd/MM/yyyy}, sujetos a modificación", ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");

        sb.AppendLine(CulturaArgentina, $"{AlinearTresColumnas("CANT", "DESCRIPCIÓN", "SUBTOTAL", ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");

        // Los renglones de artículos dados de baja no se imprimen ni suman al total (L-13).
        foreach (var renglon in lista.Renglones.Where(r => r.EstaDisponible))
        {
            string lineaRenglon = $"{renglon.Cantidad} x {FormatearMoneda(renglon.PrecioActual)}";
            sb.AppendLine(CulturaArgentina, $"{TruncarTexto(renglon.Descripcion, ancho)}");
            sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos($"  {lineaRenglon}", FormatearMoneda(renglon.Cantidad * renglon.PrecioActual), ancho)}");
            AgregarDescuentoDeLinea(sb, ancho, renglon.Descuento, renglon.MontoDescuento);
        }

        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");
        if (lista.MontoDescuento > 0m)
        {
            sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("SUBTOTAL:", FormatearMoneda(lista.TotalEstimado + lista.MontoDescuento), ancho)}");
            sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("DESCUENTO:", $"-{FormatearMoneda(lista.MontoDescuento)}", ancho)}");
        }

        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("TOTAL ESTIMADO:", FormatearMoneda(lista.TotalEstimado), ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('=', ancho)}");
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto("* DOCUMENTO NO VÁLIDO COMO FACTURA *", ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('=', ancho)}");

        string nombreArchivo = $"lista_{lista.IdLista}_{DateTime.Now:yyyyMMdd_HHmmssfff}.txt";
        await GuardarYEmitirAsync(nombreArchivo, sb.ToString(), cancellationToken);
    }

    /// <summary>Debajo del importe bruto de la línea, su descuento en negativo (RF-38).</summary>
    private static void AgregarDescuentoDeLinea(StringBuilder sb, int ancho, DescuentoDto? descuento, decimal monto)
    {
        if (descuento is not null && monto > 0m)
        {
            sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos($"  Descuento {descuento.Etiqueta}", $"-{FormatearMoneda(monto)}", ancho)}");
        }
    }

    private void AgregarEncabezadoComercio(StringBuilder sb, int ancho)
    {
        sb.AppendLine(CulturaArgentina, $"{Separador('=', ancho)}");
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto(_options.NombreComercio, ancho)}");
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto(_options.Direccion, ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('=', ancho)}");
    }

    /// <summary>
    /// Encabezado de una factura autorizada (FE-03, FE-22): además del nombre y la dirección, lleva el CUIT y la condición
    /// del emisor, que salen de <c>ConfiguracionComercial</c> y no de la configuración de la impresora, y el tipo, el
    /// código y el número del comprobante. Los demás documentos (recibos, arqueos, presupuestos, listas) son internos y
    /// usan el encabezado común, sin datos fiscales (FE-34).
    /// </summary>
    private void AgregarEncabezadoFiscal(StringBuilder sb, int ancho, DatosFiscalesTicketDto fiscal)
    {
        var comprobante = fiscal.Comprobante;
        string condicionEmisor = fiscal.CondicionFiscalEmisor switch
        {
            CondicionFiscalEmisorEnum.Monotributo => "Monotributo",
            _ => "Responsable Inscripto"
        };

        sb.AppendLine(CulturaArgentina, $"{Separador('=', ancho)}");
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto(_options.NombreComercio, ancho)}");
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto(_options.Direccion, ancho)}");
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto($"CUIT: {FormatearCuit(fiscal.CuitEmisor)}", ancho)}");
        sb.AppendLine(CulturaArgentina, $"{CentrarTexto(condicionEmisor, ancho)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('=', ancho)}");

        string letra = comprobante.TipoComprobante switch
        {
            TipoComprobanteFiscalEnum.FacturaA => "A",
            TipoComprobanteFiscalEnum.FacturaB => "B",
            _ => "C"
        };
        int codigo = CodigosArca.TipoComprobante(comprobante.TipoComprobante);

        sb.AppendLine(CulturaArgentina, $"{CentrarTexto($"FACTURA {letra}   Cód. {codigo:D2}", ancho)}");
        sb.AppendLine(CulturaArgentina, $"N.º {comprobante.NumeroFormateado}");
        sb.AppendLine(CulturaArgentina, $"Fecha:       {comprobante.FechaComprobante:dd/MM/yyyy}");
        sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");
    }

    private static void AgregarDesgloseFacturaA(StringBuilder sb, int ancho, DatosFiscalesTicketDto fiscal)
    {
        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("NETO GRAVADO:", FormatearMoneda(fiscal.ImporteNetoGravado), ancho)}");
        sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("IVA:", FormatearMoneda(fiscal.IvaContenido), ancho)}");
        if (fiscal.ImporteExento > 0m)
        {
            sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("EXENTO:", FormatearMoneda(fiscal.ImporteExento), ancho)}");
        }
    }

    /// <summary>
    /// Datos del receptor de la factura: el documento si se lo identificó y siempre su condición frente al IVA, que ARCA
    /// exige informar (RG 5616).
    /// </summary>
    private static void AgregarDatosReceptor(StringBuilder sb, DatosFiscalesTicketDto fiscal)
    {
        if (fiscal.ReceptorTipoDocumento is TipoDocumentoEnum tipo && !string.IsNullOrWhiteSpace(fiscal.ReceptorNumeroDocumento))
        {
            string numero = tipo is TipoDocumentoEnum.Cuit or TipoDocumentoEnum.Cuil
                ? FormatearCuit(fiscal.ReceptorNumeroDocumento)
                : fiscal.ReceptorNumeroDocumento;
            sb.AppendLine(CulturaArgentina, $"{tipo.ToString().ToUpperInvariant() + ":",-13}{numero}");
        }

        string condicion = fiscal.ReceptorCondicionIva switch
        {
            CondicionIvaEnum.ResponsableInscripto => "IVA Responsable Inscripto",
            CondicionIvaEnum.Monotributo => "Responsable Monotributo",
            CondicionIvaEnum.Exento => "IVA Exento",
            _ => "Consumidor Final"
        };
        sb.AppendLine(CulturaArgentina, $"Cond. IVA:   {condicion}");
    }

    /// <summary>
    /// Pie de una factura autorizada: en la B, el IVA contenido que exige la Ley 27.743 (Régimen de Transparencia Fiscal
    /// al Consumidor); en todas, el CAE, su vencimiento y la URL del QR (RG 4892), impresa como texto (Ley 6).
    /// </summary>
    private static void AgregarPieFiscal(StringBuilder sb, int ancho, DatosFiscalesTicketDto fiscal)
    {
        var comprobante = fiscal.Comprobante;

        if (comprobante.TipoComprobante == TipoComprobanteFiscalEnum.FacturaB)
        {
            AgregarCentrado(sb, "Régimen de Transparencia Fiscal al Consumidor (Ley 27.743)", ancho);
            sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("IVA Contenido:", FormatearMoneda(fiscal.IvaContenido), ancho)}");
            sb.AppendLine(CulturaArgentina, $"{AlinearDosExtremos("Otros Impuestos Nacionales Indirectos:", FormatearMoneda(0m), ancho)}");
            sb.AppendLine(CulturaArgentina, $"{Separador('-', ancho)}");
        }

        sb.AppendLine(CulturaArgentina, $"CAE: {comprobante.Cae}");
        sb.AppendLine(CulturaArgentina, $"Vto. CAE: {comprobante.FechaVtoCae:dd/MM/yyyy}");
        sb.AppendLine(CulturaArgentina, $"QR: {CodigoQrFiscal.Generar(fiscal)}");
        sb.AppendLine(CulturaArgentina, $"{Separador('=', ancho)}");
    }

    /// <summary>11 dígitos como <c>xx-xxxxxxxx-x</c>; cualquier otro texto se deja como está.</summary>
    private static string FormatearCuit(string cuit)
    {
        return cuit.Length == 11 && cuit.All(char.IsAsciiDigit)
            ? $"{cuit[..2]}-{cuit[2..10]}-{cuit[10..]}"
            : cuit;
    }

    /// <summary>Centra un texto largo repartiéndolo en las líneas que hagan falta para el ancho del ticket.</summary>
    private static void AgregarCentrado(StringBuilder sb, string texto, int ancho)
    {
        var linea = new StringBuilder();
        foreach (var palabra in texto.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (linea.Length > 0 && linea.Length + 1 + palabra.Length > ancho)
            {
                sb.AppendLine(CulturaArgentina, $"{CentrarTexto(linea.ToString(), ancho)}");
                linea.Clear();
            }

            if (linea.Length > 0)
            {
                linea.Append(' ');
            }

            linea.Append(palabra);
        }

        if (linea.Length > 0)
        {
            sb.AppendLine(CulturaArgentina, $"{CentrarTexto(linea.ToString(), ancho)}");
        }
    }

    private async Task GuardarYEmitirAsync(string nombreArchivo, string contenido, CancellationToken cancellationToken)
    {
        UltimoContenidoGenerado = contenido;

        string directorio = _options.OutputDirectory;
        if (!Directory.Exists(directorio))
        {
            Directory.CreateDirectory(directorio);
        }

        string rutaCompleta = Path.Combine(directorio, nombreArchivo);
        await File.WriteAllTextAsync(rutaCompleta, contenido, Encoding.UTF8, cancellationToken);
        UltimoArchivoGenerado = Path.GetFullPath(rutaCompleta);

        if (_options.PrintToConsole)
        {
            Console.WriteLine(contenido);
        }

        LogTicketEmitido(_logger, UltimoArchivoGenerado);
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Ticket emitido correctamente en archivo simulado: {RutaArchivo}")]
    private static partial void LogTicketEmitido(ILogger logger, string rutaArchivo);

    private static string FormatearMoneda(decimal monto)
    {
        return monto.ToString("C2", CulturaArgentina);
    }

    private static string TruncarTexto(string texto, int longitudMaxima)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return string.Empty;
        }

        return texto.Length <= longitudMaxima ? texto : texto[..(longitudMaxima - 3)] + "...";
    }

    private static string CentrarTexto(string texto, int ancho)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return string.Empty;
        }

        if (texto.Length >= ancho)
        {
            return texto;
        }

        int espaciosIzquierda = (ancho - texto.Length) / 2;
        return texto.PadLeft(texto.Length + espaciosIzquierda).PadRight(ancho);
    }

    private static string Separador(char caracter, int ancho)
    {
        return new string(caracter, Math.Max(1, ancho));
    }

    private static string AlinearDosExtremos(string izquierda, string derecha, int ancho)
    {
        int espacioDisponible = ancho - izquierda.Length - derecha.Length;
        if (espacioDisponible <= 0)
        {
            return $"{izquierda} {derecha}";
        }

        return izquierda + new string(' ', espacioDisponible) + derecha;
    }

    private static string AlinearTresColumnas(string col1, string col2, string col3, int ancho)
    {
        int anchoCol1 = 6;
        int anchoCol3 = 12;
        int anchoCol2 = Math.Max(10, ancho - anchoCol1 - anchoCol3);

        string p1 = col1.PadRight(anchoCol1);
        string p2 = col2.Length > anchoCol2 ? col2[..(anchoCol2 - 1)] + " " : col2.PadRight(anchoCol2);
        string p3 = col3.PadLeft(anchoCol3);

        return $"{p1}{p2}{p3}";
    }
}
