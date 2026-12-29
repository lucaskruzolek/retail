using Retail.Domain.Common;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;

namespace Retail.Domain.Entities;

/// <summary>
/// Comprobante fiscal electrónico de una venta o de una liquidación de cuenta corriente (Módulos 5.2 y 5.10). Es una raíz de agregado propia (FE-16): referencia a la
/// venta solo por identidad, sin navegación, porque su ciclo de vida (reintentos, conciliación con ARCA) es
/// independiente del de la venta. Máquina de estados:
/// <c>PendienteDeEmision → Incierto → Autorizado | Rechazado | PendienteDeEmision</c>. Primero se persiste la
/// intención con el número reservado (<see cref="ReservarNumero"/>) y recién después se pide el CAE, de modo que un
/// corte de red deja un <c>Incierto</c> reconciliable y nunca un comprobante duplicado. Un incierto jamás cambia sus
/// datos; un rechazado sí puede rearmarse (FE-17), porque es seguro que no se emitió.
/// </summary>
public class ComprobanteFiscal : BaseEntity, IAggregateRoot
{
    public const int LongitudMaximaMotivo = 500;
    public const int LongitudCae = 14;

    protected ComprobanteFiscal()
    {
    }

    /// <summary>Venta que documenta, o <c>null</c> si documenta una liquidación (LQ-17).</summary>
    public int? IdVenta { get; private set; }

    /// <summary>Liquidación de cuenta corriente que documenta, o <c>null</c> si documenta una venta (LQ-17).</summary>
    public int? IdLiquidacion { get; private set; }

    public TipoComprobanteFiscalEnum TipoComprobante { get; private set; }

    public int PuntoVenta { get; private set; }

    public ReceptorFiscal Receptor { get; private set; } = null!;

    public decimal ImporteTotal { get; private set; }

    public EstadoComprobanteFiscalEnum Estado { get; private set; }

    public int? NumeroComprobante { get; private set; }

    public string? Cae { get; private set; }

    public DateOnly? FechaVtoCae { get; private set; }

    /// <summary>Fecha informada a ARCA en el comprobante autorizado.</summary>
    public DateOnly? FechaComprobante { get; private set; }

    /// <summary>Instante UTC en que se registró la autorización.</summary>
    public DateTime? FechaAutorizacion { get; private set; }

    public string? MotivoUltimoError { get; private set; }

    public int CantidadIntentos { get; private set; }

    /// <summary>Instante UTC del último intento.</summary>
    public DateTime? FechaUltimoIntento { get; private set; }

    public bool EstaAutorizado => Estado == EstadoComprobanteFiscalEnum.Autorizado;

    /// <summary>Un incierto debe resolverse consultando a ARCA antes de reintentar.</summary>
    public bool RequiereConciliacion => Estado == EstadoComprobanteFiscalEnum.Incierto;

    /// <summary>Crea el comprobante en <c>PendienteDeEmision</c>.</summary>
    /// <exception cref="DomainException">Algún dato no es válido o el tipo no es coherente con el receptor.</exception>
    public static ComprobanteFiscal Crear(
        int idVenta,
        TipoComprobanteFiscalEnum tipo,
        int puntoVenta,
        ReceptorFiscal receptor,
        decimal importeTotal)
    {
        if (idVenta <= 0)
        {
            throw new DomainException("El comprobante debe pertenecer a una venta.");
        }

        var comprobante = Crear(tipo, puntoVenta, receptor, importeTotal);
        comprobante.IdVenta = idVenta;
        return comprobante;
    }

    /// <summary>Crea en <c>PendienteDeEmision</c> la factura única de una liquidación de cuenta corriente (RF-39).</summary>
    /// <exception cref="DomainException">Algún dato no es válido o el tipo no es coherente con el receptor.</exception>
    public static ComprobanteFiscal CrearParaLiquidacion(
        int idLiquidacion,
        TipoComprobanteFiscalEnum tipo,
        int puntoVenta,
        ReceptorFiscal receptor,
        decimal importeTotal)
    {
        if (idLiquidacion <= 0)
        {
            throw new DomainException("El comprobante debe pertenecer a una liquidación.");
        }

        var comprobante = Crear(tipo, puntoVenta, receptor, importeTotal);
        comprobante.IdLiquidacion = idLiquidacion;
        return comprobante;
    }

    private static ComprobanteFiscal Crear(
        TipoComprobanteFiscalEnum tipo,
        int puntoVenta,
        ReceptorFiscal receptor,
        decimal importeTotal)
    {
        ReglasComprobanteFiscal.ExigirPuntoVenta(puntoVenta);
        ValidarTipoYReceptor(tipo, receptor);

        if (importeTotal <= 0m)
        {
            throw new DomainException("El importe del comprobante debe ser mayor que cero.");
        }

        return new ComprobanteFiscal
        {
            TipoComprobante = tipo,
            PuntoVenta = puntoVenta,
            Receptor = receptor,
            ImporteTotal = importeTotal,
            Estado = EstadoComprobanteFiscalEnum.PendienteDeEmision
        };
    }

    /// <summary>Registro de intención: se persiste antes de pedir el CAE. Pasa a <c>Incierto</c>.</summary>
    public void ReservarNumero(int numero, DateTime ahoraUtc)
    {
        ExigirEstado(EstadoComprobanteFiscalEnum.PendienteDeEmision, "reservar el número de");

        if (numero < 1)
        {
            throw new DomainException("El número de comprobante debe ser mayor o igual a 1.");
        }

        NumeroComprobante = numero;
        Estado = EstadoComprobanteFiscalEnum.Incierto;
        CantidadIntentos++;
        FechaUltimoIntento = ahoraUtc;
    }

    /// <summary>ARCA autorizó el comprobante.</summary>
    public void Autorizar(string cae, DateOnly fechaVtoCae, DateOnly fechaComprobante, DateTime ahoraUtc)
    {
        ExigirEstado(EstadoComprobanteFiscalEnum.Incierto, "autorizar");

        if (cae is null || cae.Length != LongitudCae || !cae.All(char.IsAsciiDigit))
        {
            throw new DomainException($"El CAE debe tener exactamente {LongitudCae} dígitos.");
        }

        Cae = cae;
        FechaVtoCae = fechaVtoCae;
        FechaComprobante = fechaComprobante;
        FechaAutorizacion = ahoraUtc;
        MotivoUltimoError = null;
        Estado = EstadoComprobanteFiscalEnum.Autorizado;
    }

    /// <summary>Se comprobó que el número no se usó: se libera y el comprobante vuelve a pendiente.</summary>
    public void LiberarNumero(string motivo, DateTime ahoraUtc)
    {
        ExigirEstado(EstadoComprobanteFiscalEnum.Incierto, "liberar el número de");

        MotivoUltimoError = NormalizarMotivo(motivo);
        NumeroComprobante = null;
        Estado = EstadoComprobanteFiscalEnum.PendienteDeEmision;
        FechaUltimoIntento = ahoraUtc;
    }

    /// <summary>ARCA rechazó el comprobante con certeza; el número se libera.</summary>
    public void Rechazar(string motivo, DateTime ahoraUtc)
    {
        ExigirEstado(EstadoComprobanteFiscalEnum.Incierto, "rechazar");

        MotivoUltimoError = NormalizarMotivo(motivo);
        NumeroComprobante = null;
        Estado = EstadoComprobanteFiscalEnum.Rechazado;
        FechaUltimoIntento = ahoraUtc;
    }

    /// <summary>Un intento que no llegó a una conclusión: suma el intento y conserva el estado.</summary>
    public void RegistrarIntentoFallido(string motivo, DateTime ahoraUtc)
    {
        if (Estado is not (EstadoComprobanteFiscalEnum.PendienteDeEmision or EstadoComprobanteFiscalEnum.Incierto))
        {
            throw new TransicionComprobanteFiscalInvalidaException(Estado, "registrar un intento fallido en");
        }

        MotivoUltimoError = NormalizarMotivo(motivo);
        CantidadIntentos++;
        FechaUltimoIntento = ahoraUtc;
    }

    /// <summary>Un rechazado vuelve a pendiente con otro tipo y receptor (FE-17).</summary>
    public void Rearmar(TipoComprobanteFiscalEnum tipo, ReceptorFiscal receptor)
    {
        ExigirEstado(EstadoComprobanteFiscalEnum.Rechazado, "rearmar");
        ValidarTipoYReceptor(tipo, receptor);

        TipoComprobante = tipo;
        Receptor = receptor;
        Estado = EstadoComprobanteFiscalEnum.PendienteDeEmision;
    }

    private static void ValidarTipoYReceptor(TipoComprobanteFiscalEnum tipo, ReceptorFiscal receptor)
    {
        if (!Enum.IsDefined(tipo))
        {
            throw new DomainException("El tipo de comprobante no es válido.");
        }

        if (receptor is null)
        {
            throw new DomainException("El comprobante requiere los datos fiscales del receptor.");
        }

        if (tipo == TipoComprobanteFiscalEnum.FacturaA
            && (receptor.CondicionIva != CondicionIvaEnum.ResponsableInscripto
                || receptor.TipoDocumento != TipoDocumentoEnum.Cuit))
        {
            throw new DomainException("La Factura A exige un receptor Responsable Inscripto identificado con CUIT.");
        }
    }

    private void ExigirEstado(EstadoComprobanteFiscalEnum esperado, string operacion)
    {
        if (Estado != esperado)
        {
            throw new TransicionComprobanteFiscalInvalidaException(Estado, operacion);
        }
    }

    private static string NormalizarMotivo(string motivo)
    {
        var recortado = motivo?.Trim();
        if (string.IsNullOrEmpty(recortado))
        {
            throw new DomainException("El motivo es obligatorio.");
        }

        return recortado.Length > LongitudMaximaMotivo ? recortado[..LongitudMaximaMotivo] : recortado;
    }
}
