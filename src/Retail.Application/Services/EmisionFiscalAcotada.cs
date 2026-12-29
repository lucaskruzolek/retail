using Retail.Application.DTOs.Fiscal;

namespace Retail.Application.Services;

/// <summary>
/// Emisión de un comprobante dentro del presupuesto de tiempo del mostrador (FE-11), compartida por el cobro
/// (<see cref="VentaService"/>), la liquidación (<see cref="LiquidacionService"/>) y la facturación posterior
/// (<see cref="FiscalService"/>, VF-07): hay un solo camino de
/// emisión y una sola política de no fallar.
/// </summary>
internal static class EmisionFiscalAcotada
{
    /// <summary>
    /// Lleva el comprobante a su estado final sin lanzar nunca. La emisión corre con el presupuesto de
    /// tiempo configurado; si se agota, si el usuario cancela o si falla por cualquier otro motivo, el comprobante
    /// queda donde lo dejó la emisión (la reserva del número se guarda antes de enviar, FE-12): se relee su estado con
    /// <see cref="CancellationToken.None"/> (FE-35) y, si ni eso se puede, se devuelve <paramref name="respaldo"/>.
    /// </summary>
    public static async Task<ComprobanteFiscalDto> EmitirSinFallarAsync(
        Func<CancellationToken, Task<ComprobanteFiscalDto?>> emitir,
        Func<CancellationToken, Task<ComprobanteFiscalDto?>> releer,
        ComprobanteFiscalDto respaldo,
        PresupuestoEmisionFiscal presupuestoEmision,
        TimeProvider reloj,
        CancellationToken cancellationToken)
    {
        try
        {
            using var presupuesto = new CancellationTokenSource(presupuestoEmision.Duracion, reloj);
            using var enlazado = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, presupuesto.Token);

            var emitido = await emitir(enlazado.Token);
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
            var actual = await releer(CancellationToken.None);
            if (actual is not null)
            {
                return actual;
            }
        }
        catch (Exception)
        {
            // Ni siquiera se pudo releer: se devuelve lo que se guardó al crear el comprobante.
        }

        return respaldo;
    }
}
