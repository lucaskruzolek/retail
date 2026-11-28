namespace Retail.Domain.Exceptions;

/// <summary>
/// Excepción lanzada cuando se intenta cobrar desde una terminal que no tiene punto de venta fiscal asignado y el
/// comercio factura electrónicamente (Módulo 5.2, FE-10). Es un error de configuración y no una contingencia de red:
/// el cobro se rechaza antes de confirmar la venta.
/// </summary>
public class TerminalSinPuntoVentaException : DomainException
{
    public string NombreTerminal { get; }

    public TerminalSinPuntoVentaException(string nombreTerminal)
        : base(
            $"La terminal «{nombreTerminal}» no tiene un punto de venta fiscal asignado, por lo que no puede cobrar. " +
            "Un Gerente debe asignarlo en Ajustes.")
    {
        NombreTerminal = nombreTerminal;
    }
}
