using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Retail.App.Services;
using Retail.Application.DTOs.Fiscal;
using Retail.Domain.Enums;

namespace Retail.App.ViewModels.Fiscal;

/// <summary>
/// Fila de la grilla de la Consola Fiscal (IU-07): un comprobante no autorizado con lo que la pantalla necesita para
/// mostrarlo y la marca de selección del lote. Tras un reintento la fila se actualiza en el lugar (<see cref="Actualizar"/>):
/// si el comprobante quedó autorizado sigue a la vista, para poder reimprimir su factura (FE-23), hasta que se
/// recargue la lista.
/// </summary>
public partial class ComprobanteFiscalFila : ObservableObject
{
    private static readonly CultureInfo CulturaArgentina = CultureInfo.GetCultureInfo("es-AR");

    private const string SinNumero = "Sin número";
    private const string ConsumidorFinal = "Consumidor Final";
    private const int LargoMaximoMotivo = 90;

    [ObservableProperty]
    private bool _estaSeleccionado;

    public ComprobanteFiscalFila(ComprobanteFiscalDto comprobante)
    {
        Comprobante = comprobante ?? throw new ArgumentNullException(nameof(comprobante));
    }

    public ComprobanteFiscalDto Comprobante { get; private set; }

    public int IdComprobante => Comprobante.IdComprobante;

    public int? IdVenta => Comprobante.IdVenta;

    public int? IdLiquidacion => Comprobante.IdLiquidacion;

    public EstadoComprobanteFiscalEnum Estado => Comprobante.Estado;

    /// <summary>Un comprobante autorizado ya no se reintenta: sale del lote y ofrece la reimpresión.</summary>
    public bool PuedeSeleccionarse => Estado != EstadoComprobanteFiscalEnum.Autorizado;

    public bool PuedeReimprimir => Estado == EstadoComprobanteFiscalEnum.Autorizado;

    /// <summary>Clave del chip de estado en la plantilla de la vista.</summary>
    public string EstadoVisual => Estado.ToString();

    public string EstadoTexto => Estado switch
    {
        EstadoComprobanteFiscalEnum.PendienteDeEmision => "Pendiente de emisión",
        EstadoComprobanteFiscalEnum.Incierto => "Incierto",
        EstadoComprobanteFiscalEnum.Autorizado => "Autorizado",
        EstadoComprobanteFiscalEnum.Rechazado => "Rechazado",
        _ => Estado.ToString()
    };

    /// <summary>Qué significa el estado y qué pasa al reintentar: lo muestra el tooltip del chip.</summary>
    public string EstadoDetalle => Estado switch
    {
        EstadoComprobanteFiscalEnum.PendienteDeEmision => "Sin número reservado: es seguro que ARCA no lo emitió. Al reintentar se envía.",
        EstadoComprobanteFiscalEnum.Incierto => "No se sabe si ARCA lo autorizó. Al reintentar se consulta a ARCA antes de enviarlo de nuevo.",
        EstadoComprobanteFiscalEnum.Autorizado => "ARCA lo autorizó. Puede reimprimir la factura.",
        EstadoComprobanteFiscalEnum.Rechazado => "ARCA lo rechazó. Al reintentar se rearma y se envía de nuevo.",
        _ => string.Empty
    };

    /// <summary>Número de la venta, o de la liquidación de cuenta corriente con el prefijo «Liq.».</summary>
    public string VentaTexto => IdLiquidacion is int idLiquidacion
        ? $"Liq. {idLiquidacion.ToString(CulturaArgentina)}"
        : IdVenta?.ToString(CulturaArgentina) ?? string.Empty;

    /// <summary>Origen del comprobante, para los avisos.</summary>
    public string OrigenTexto => IdLiquidacion is int liquidacion ? $"liquidación {liquidacion}" : $"venta {IdVenta}";

    /// <summary>Descripción de la acción que lleva al origen del comprobante.</summary>
    public string VerOrigenTexto => IdLiquidacion is null
        ? "Ver la venta de este comprobante"
        : "Ver el cliente de esta liquidación";

    public string FechaTexto
    {
        get
        {
            if (Comprobante.FechaVenta is DateTime fechaVenta)
            {
                return ConversionHora.AHoraLocal(fechaVenta).ToString("dd/MM/yyyy HH:mm", CulturaArgentina);
            }

            return Comprobante.FechaComprobante?.ToString("dd/MM/yyyy", CulturaArgentina) ?? string.Empty;
        }
    }

    public string ClienteTexto => string.IsNullOrWhiteSpace(Comprobante.ClienteNombre) ? ConsumidorFinal : Comprobante.ClienteNombre;

    public string NumeroTexto => Comprobante.NumeroFormateado ?? SinNumero;

    public string TipoTexto => Comprobante.TipoComprobante switch
    {
        TipoComprobanteFiscalEnum.FacturaA => "Factura A",
        TipoComprobanteFiscalEnum.FacturaB => "Factura B",
        TipoComprobanteFiscalEnum.FacturaC => "Factura C",
        _ => Comprobante.TipoComprobante.ToString()
    };

    public decimal Importe => Comprobante.ImporteTotal;

    public int Intentos => Comprobante.CantidadIntentos;

    /// <summary>Último motivo de error, recortado para la celda; el tooltip muestra el texto completo (<see cref="MotivoCompleto"/>).</summary>
    public string MotivoTexto
    {
        get
        {
            var motivo = MotivoCompleto;
            return motivo.Length <= LargoMaximoMotivo ? motivo : motivo[..LargoMaximoMotivo].TrimEnd() + "…";
        }
    }

    public string MotivoCompleto => Comprobante.MotivoUltimoError?.Trim() ?? string.Empty;

    /// <summary>
    /// Toma el comprobante que devolvió el reintento. El lote no trae la fecha de la venta ni el cliente (solo los arma la
    /// consulta de la consola), así que se conservan los de la fila.
    /// </summary>
    public void Actualizar(ComprobanteFiscalDto actualizado)
    {
        ArgumentNullException.ThrowIfNull(actualizado);

        Comprobante = actualizado with
        {
            FechaVenta = actualizado.FechaVenta ?? Comprobante.FechaVenta,
            ClienteNombre = actualizado.ClienteNombre ?? Comprobante.ClienteNombre
        };

        if (!PuedeSeleccionarse)
        {
            EstaSeleccionado = false;
        }

        // Cambiaron casi todas las propiedades derivadas: se refresca la fila entera
        OnPropertyChanged(string.Empty);
    }
}
