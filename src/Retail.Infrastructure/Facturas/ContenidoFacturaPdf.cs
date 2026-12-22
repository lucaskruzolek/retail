using System.Globalization;
using Retail.Application.DTOs.Fiscal;
using Retail.Domain.Enums;
using Retail.Infrastructure.ExternalServices.ArcaSdk;
using Retail.Infrastructure.Hardware;

namespace Retail.Infrastructure.Facturas;

/// <summary>
/// Todos los textos y la imagen que se imprimen en la factura en PDF (VF-16, VF-17, RF-33), ya formateados. Es el
/// modelo intermedio entre el <see cref="FacturaPdfDto"/> y el compositor de QuestPDF: separa «qué se dice» de «cómo se
/// dibuja» y permite verificar con tests el contenido del documento (QuestPDF comprime las páginas, así que buscar
/// texto en los bytes del PDF no prueba nada). No lleva el logo de ARCA ni marcas de terceros (VF-18).
/// </summary>
internal sealed record ContenidoFacturaPdf(
    string Letra,
    string CodigoComprobante,
    string RazonSocial,
    string DomicilioComercial,
    string CondicionIvaEmisor,
    string Titulo,
    string Numero,
    string FechaEmision,
    string Cuit,
    string IngresosBrutos,
    string InicioActividades,
    string ReceptorNombre,
    string ReceptorDocumento,
    string ReceptorCondicionIva,
    string? ReceptorDomicilio,
    string CondicionVenta,
    bool DiscriminaIva,
    IReadOnlyList<RenglonFacturaPdf> Renglones,
    IReadOnlyList<FilaTotalFacturaPdf> Totales,
    string? LeyendaIvaContenido,
    string Cae,
    string VencimientoCae,
    string LeyendaAutorizado,
    byte[] ImagenQr)
{
    internal const string TextoOriginal = "ORIGINAL";
    internal const string TextoAutorizado = "Comprobante autorizado";
    internal const string ConsumidorFinal = "Consumidor Final";
    internal const string DocumentoSinIdentificar = "Sin identificar";

    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

    /// <summary>Importe en pesos con el formato argentino: <c>$ 1.234,56</c>.</summary>
    internal static string Importe(decimal valor)
    {
        return valor.ToString("C2", Cultura);
    }

    /// <summary>CUIT con guiones <c>XX-XXXXXXXX-X</c>; si no tiene 11 dígitos se imprime tal como viene.</summary>
    internal static string FormatearCuit(string cuit)
    {
        var digitos = new string(cuit.Where(char.IsDigit).ToArray());

        return digitos.Length == 11
            ? $"{digitos[..2]}-{digitos[2..10]}-{digitos[10..]}"
            : cuit;
    }

    /// <summary>Compone el contenido de una factura autorizada.</summary>
    /// <exception cref="ArgumentException">El comprobante no está autorizado: sin CAE no hay factura que imprimir.</exception>
    public static ContenidoFacturaPdf Crear(FacturaPdfDto factura)
    {
        ArgumentNullException.ThrowIfNull(factura);

        var comprobante = factura.Comprobante;
        var tipo = comprobante.TipoComprobante;
        var discriminaIva = tipo == TipoComprobanteFiscalEnum.FacturaA;

        // Genera la URL del QR, que además exige que el comprobante esté autorizado (CAE, número y fecha).
        var imagenQr = ImagenQrFiscal.Generar(factura.DatosQr);

        var cae = comprobante.Cae!;
        var fechaEmision = comprobante.FechaComprobante!.Value;
        var vencimiento = comprobante.FechaVtoCae
            ?? throw new ArgumentException("El comprobante autorizado no tiene vencimiento de CAE.", nameof(factura));

        var emisor = factura.Emisor;
        var receptor = factura.Receptor;

        return new ContenidoFacturaPdf(
            Letra: LetraDe(tipo),
            CodigoComprobante: $"CÓD. {CodigosArca.TipoComprobante(tipo):D2}",
            RazonSocial: emisor.RazonSocial,
            DomicilioComercial: emisor.DomicilioComercial,
            CondicionIvaEmisor: emisor.CondicionFiscal == CondicionFiscalEmisorEnum.Monotributo
                ? "Monotributo"
                : "Responsable Inscripto",
            Titulo: "FACTURA",
            Numero: comprobante.NumeroFormateado
                ?? throw new ArgumentException("El comprobante autorizado no tiene número.", nameof(factura)),
            FechaEmision: Fecha(fechaEmision),
            Cuit: FormatearCuit(emisor.Cuit),
            IngresosBrutos: emisor.IngresosBrutos,
            InicioActividades: Fecha(emisor.InicioActividades),
            ReceptorNombre: string.IsNullOrWhiteSpace(receptor.Nombre) ? ConsumidorFinal : receptor.Nombre,
            ReceptorDocumento: DocumentoDe(receptor),
            ReceptorCondicionIva: CondicionIvaDe(receptor.CondicionIva),
            ReceptorDomicilio: string.IsNullOrWhiteSpace(receptor.DomicilioFiscal) ? null : receptor.DomicilioFiscal,
            CondicionVenta: factura.CondicionVenta == CondicionVentaFacturaEnum.CuentaCorriente ? "Cuenta corriente" : "Contado",
            DiscriminaIva: discriminaIva,
            Renglones: factura.Renglones.Select(r => CrearRenglon(r, discriminaIva)).ToList(),
            Totales: CrearTotales(factura, tipo),
            LeyendaIvaContenido: tipo == TipoComprobanteFiscalEnum.FacturaB
                ? $"Régimen de Transparencia Fiscal al Consumidor (Ley 27.743): IVA contenido {Importe(factura.ImporteIva)}"
                : null,
            Cae: cae,
            VencimientoCae: Fecha(vencimiento),
            LeyendaAutorizado: TextoAutorizado,
            ImagenQr: imagenQr);
    }

    /// <summary>Todos los textos del documento, en el orden en que se imprimen.</summary>
    public IEnumerable<string> TodosLosTextos()
    {
        yield return TextoOriginal;
        yield return Letra;
        yield return CodigoComprobante;
        yield return RazonSocial;
        yield return DomicilioComercial;
        yield return CondicionIvaEmisor;
        yield return Titulo;
        yield return Numero;
        yield return FechaEmision;
        yield return Cuit;
        yield return IngresosBrutos;
        yield return InicioActividades;
        yield return ReceptorNombre;
        yield return ReceptorDocumento;
        yield return ReceptorCondicionIva;

        if (ReceptorDomicilio is not null)
        {
            yield return ReceptorDomicilio;
        }

        yield return CondicionVenta;

        foreach (var renglon in Renglones)
        {
            yield return renglon.Descripcion;
            yield return renglon.Cantidad;
            yield return renglon.PrecioUnitario;

            if (renglon.Alicuota is not null)
            {
                yield return renglon.Alicuota;
            }

            if (renglon.Bonificacion is not null)
            {
                yield return renglon.Bonificacion;
            }

            yield return renglon.Importe;
        }

        foreach (var fila in Totales)
        {
            yield return fila.Etiqueta;
            yield return fila.Importe;
        }

        if (LeyendaIvaContenido is not null)
        {
            yield return LeyendaIvaContenido;
        }

        yield return Cae;
        yield return VencimientoCae;
        yield return LeyendaAutorizado;
    }

    private static string LetraDe(TipoComprobanteFiscalEnum tipo)
    {
        return tipo switch
        {
            TipoComprobanteFiscalEnum.FacturaA => "A",
            TipoComprobanteFiscalEnum.FacturaB => "B",
            TipoComprobanteFiscalEnum.FacturaC => "C",
            _ => throw new ArgumentOutOfRangeException(nameof(tipo), tipo, "Tipo de comprobante fiscal desconocido.")
        };
    }

    private static string Fecha(DateOnly fecha)
    {
        return fecha.ToString("dd/MM/yyyy", Cultura);
    }

    private static string DocumentoDe(ReceptorFacturaDto receptor)
    {
        if (receptor.TipoDocumento is not TipoDocumentoEnum tipo || string.IsNullOrWhiteSpace(receptor.NumeroDocumento))
        {
            return DocumentoSinIdentificar;
        }

        var numero = tipo == TipoDocumentoEnum.Cuit || tipo == TipoDocumentoEnum.Cuil
            ? FormatearCuit(receptor.NumeroDocumento)
            : receptor.NumeroDocumento;

        return $"{tipo.ToString().ToUpperInvariant()} {numero}";
    }

    private static string CondicionIvaDe(CondicionIvaEnum condicion)
    {
        return condicion switch
        {
            CondicionIvaEnum.ConsumidorFinal => ConsumidorFinal,
            CondicionIvaEnum.ResponsableInscripto => "Responsable Inscripto",
            CondicionIvaEnum.Monotributo => "Monotributo",
            CondicionIvaEnum.Exento => "IVA Exento",
            _ => throw new ArgumentOutOfRangeException(nameof(condicion), condicion, "Condición de IVA desconocida.")
        };
    }

    /// <summary>
    /// En la Factura A los precios y los importes van sin IVA (el IVA se discrimina abajo); en la B y la C van con IVA.
    /// </summary>
    private static RenglonFacturaPdf CrearRenglon(RenglonFacturaDto renglon, bool discriminaIva)
    {
        return new RenglonFacturaPdf(
            Descripcion: renglon.Descripcion,
            Cantidad: renglon.Cantidad.ToString(Cultura),
            PrecioUnitario: Importe(discriminaIva ? renglon.PrecioUnitarioSinIva : renglon.PrecioUnitario),
            Alicuota: discriminaIva ? Porcentaje(renglon) : null,
            Bonificacion: renglon.Bonificacion > 0m
                ? "-" + Importe(discriminaIva ? renglon.BonificacionSinIva : renglon.Bonificacion)
                : null,
            Importe: Importe(discriminaIva ? renglon.ImporteSinIva : renglon.Importe));
    }

    private static string Porcentaje(RenglonFacturaDto renglon)
    {
        return renglon.TratamientoIva == TratamientoIvaEnum.Exento
            ? "Exento"
            : renglon.AlicuotaPorcentaje.ToString("0.##", Cultura) + "%";
    }

    private static List<FilaTotalFacturaPdf> CrearTotales(FacturaPdfDto factura, TipoComprobanteFiscalEnum tipo)
    {
        var filas = new List<FilaTotalFacturaPdf>();

        if (factura.Descuento > 0m && tipo != TipoComprobanteFiscalEnum.FacturaA)
        {
            filas.Add(new FilaTotalFacturaPdf("Subtotal", Importe(factura.Subtotal), EsTotal: false));
            filas.Add(new FilaTotalFacturaPdf("Descuento", "-" + Importe(factura.Descuento), EsTotal: false));
        }

        if (tipo == TipoComprobanteFiscalEnum.FacturaA)
        {
            // En la A todo el bloque va sin IVA, como los renglones. El descuento neto es la diferencia entre la suma
            // de los renglones sin IVA y la base oficial (neto gravado + exento) de DesgloseIva: así Subtotal −
            // Descuento + IVA = Total siempre, y el redondeo de cada renglón queda absorbido en el descuento.
            if (factura.Descuento > 0m)
            {
                decimal subtotalNeto = factura.Renglones.Sum(r => r.ImporteSinIva);
                decimal descuentoNeto = subtotalNeto - (factura.ImporteNetoGravado + factura.ImporteExento);
                filas.Add(new FilaTotalFacturaPdf("Subtotal", Importe(subtotalNeto), EsTotal: false));
                filas.Add(new FilaTotalFacturaPdf("Descuento", "-" + Importe(descuentoNeto), EsTotal: false));
            }

            filas.Add(new FilaTotalFacturaPdf("Importe neto gravado", Importe(factura.ImporteNetoGravado), EsTotal: false));

            foreach (var alicuota in factura.Alicuotas.OrderByDescending(a => a.AlicuotaPorcentaje))
            {
                filas.Add(new FilaTotalFacturaPdf(
                    $"IVA {alicuota.AlicuotaPorcentaje.ToString("0.##", Cultura)}%",
                    Importe(alicuota.ImporteIva),
                    EsTotal: false));
            }

            if (factura.ImporteExento > 0m)
            {
                filas.Add(new FilaTotalFacturaPdf("Importe exento", Importe(factura.ImporteExento), EsTotal: false));
            }
        }

        filas.Add(new FilaTotalFacturaPdf("TOTAL", Importe(factura.Total), EsTotal: true));
        return filas;
    }
}
