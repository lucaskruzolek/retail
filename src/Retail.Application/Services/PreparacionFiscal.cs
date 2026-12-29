using Retail.Application.Interfaces.Persistence;
using Retail.Domain.Common;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;

namespace Retail.Application.Services;

/// <summary>
/// Validaciones fiscales previas a un cobro, compartidas por la venta (<see cref="VentaService"/>) y la liquidación de
/// cuenta corriente (<see cref="LiquidacionService"/>): se detecta antes de cobrar lo que ARCA rechazaría.
/// </summary>
internal static class PreparacionFiscal
{
    /// <summary>
    /// Lo que se decide antes de confirmar el cobro y se necesita después para emitir e imprimir: tipo, punto de venta
    /// y receptor del comprobante (FE-05, FE-10, FE-17) y el emisor (FE-03).
    /// </summary>
    public sealed record Datos(
        TipoComprobanteFiscalEnum Tipo,
        int PuntoVenta,
        ReceptorFiscal Receptor,
        string CuitEmisor,
        CondicionFiscalEmisorEnum CondicionFiscalEmisor);

    /// <summary>
    /// Valida lo fiscal y fija el tipo, el punto de venta y el receptor del comprobante (FE-31). Devuelve <c>null</c>
    /// si la facturación no está activa (sin CUIT cargado) o si no hay importe (FE-30: sin operación onerosa no hay nada
    /// que documentar). No modifica ningún agregado: todo lo que puede fallar falla acá.
    /// </summary>
    /// <exception cref="TerminalSinPuntoVentaException">La terminal del turno no tiene punto de venta (FE-10).</exception>
    /// <exception cref="ReceptorNoIdentificadoException">El total alcanza el tope y no hay cliente (FE-20).</exception>
    /// <exception cref="DomainException">Cliente Responsable Inscripto sin CUIT (FE-21).</exception>
    public static async Task<Datos?> PrepararAsync(
        IRepository<ConfiguracionComercial> configuraciones,
        IRepository<Terminal> terminales,
        decimal total,
        int idTerminal,
        Cliente? cliente,
        CancellationToken cancellationToken)
    {
        var configuracion = await configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken);
        if (configuracion is null || !configuracion.TieneDatosFiscales || total <= 0m)
        {
            return null;
        }

        var terminal = await terminales.GetByIdAsync(idTerminal, cancellationToken)
            ?? throw new DomainException($"No se encontró la terminal {idTerminal} del turno.");
        if (terminal.PuntoVenta is not int puntoVenta)
        {
            throw new TerminalSinPuntoVentaException(terminal.Nombre);
        }

        ReglasComprobanteFiscal.ExigirIdentificacionDelReceptor(
            configuracion.CondicionFiscalEmisor,
            total,
            configuracion.TopeConsumidorFinalAnonimo,
            cliente);

        var receptor = cliente is null ? ReceptorFiscal.ConsumidorFinalAnonimo() : ReceptorFiscal.Desde(cliente);
        var tipo = ReglasComprobanteFiscal.DeterminarTipo(configuracion.CondicionFiscalEmisor, receptor.CondicionIva);

        return new Datos(tipo, puntoVenta, receptor, configuracion.CuitEmisor!, configuracion.CondicionFiscalEmisor);
    }
}
