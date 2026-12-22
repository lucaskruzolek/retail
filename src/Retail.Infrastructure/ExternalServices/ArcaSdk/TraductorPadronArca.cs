using System.Net;
using System.Text.Json.Serialization;
using Retail.Application.DTOs.Fiscal;
using Retail.Domain.Common;
using Retail.Domain.Enums;

namespace Retail.Infrastructure.ExternalServices.ArcaSdk;

/// <summary>
/// Traduce el contribuyente que informa el sidecar (<c>/v1/padron</c>, ya aplanado y sin interpretar, PA-03) al
/// vocabulario del dominio. Es el único lugar que conoce los códigos de impuesto de ARCA, igual que
/// <see cref="CodigosArca"/> con los de los comprobantes: si ARCA cambia un código, solo cambia este archivo.
/// </summary>
internal static class TraductorPadronArca
{
    /// <summary>Código de impuesto de ARCA: IVA.</summary>
    internal const int ImpuestoIva = 30;

    /// <summary>Código de impuesto de ARCA: IVA exento.</summary>
    internal const int ImpuestoIvaExento = 32;

    private const string PersonaFisica = "FISICA";
    private const string ClaveActiva = "ACTIVO";

    /// <summary>Traduce el contribuyente y devuelve los datos junto con las advertencias para el usuario.</summary>
    public static (DatosPadronDto Datos, IReadOnlyList<string> Advertencias) Traducir(ContribuyenteArca contribuyente)
    {
        ArgumentNullException.ThrowIfNull(contribuyente);

        var advertencias = new List<string>();

        var nombre = NombreDe(contribuyente);
        if (nombre is null)
        {
            advertencias.Add("ARCA no informó el nombre ni la razón social.");
        }

        var claveActiva = string.Equals(contribuyente.EstadoClave, ClaveActiva, StringComparison.OrdinalIgnoreCase);
        if (!claveActiva)
        {
            var estado = string.IsNullOrWhiteSpace(contribuyente.EstadoClave) ? "sin estado informado" : $"estado: {contribuyente.EstadoClave}";
            advertencias.Add($"La clave fiscal del contribuyente no está activa ({estado}).");
        }

        advertencias.AddRange(contribuyente.Errores ?? []);

        var datos = new DatosPadronDto
        {
            RazonSocialONombre = nombre,
            CondicionIva = CondicionIvaDe(contribuyente),
            DomicilioFiscal = DomicilioDe(contribuyente.DomicilioFiscal),
            ClaveActiva = claveActiva
        };

        return (datos, advertencias);
    }

    /// <summary>PA-05: monotributo, luego IVA (30), luego IVA exento (32); sin ninguno, consumidor final.</summary>
    private static CondicionIvaEnum CondicionIvaDe(ContribuyenteArca contribuyente)
    {
        var impuestos = contribuyente.IdImpuestosActivos ?? [];

        if (contribuyente.EsMonotributista)
        {
            return CondicionIvaEnum.Monotributo;
        }

        if (impuestos.Contains(ImpuestoIva))
        {
            return CondicionIvaEnum.ResponsableInscripto;
        }

        return impuestos.Contains(ImpuestoIvaExento) ? CondicionIvaEnum.Exento : CondicionIvaEnum.ConsumidorFinal;
    }

    /// <summary>PA-06: la razón social para una persona jurídica; "APELLIDO, NOMBRE" para una física.</summary>
    private static string? NombreDe(ContribuyenteArca contribuyente)
    {
        var razonSocial = Limpiar(contribuyente.RazonSocial);
        var apellidoYNombre = string.Join(", ", new[] { Limpiar(contribuyente.Apellido), Limpiar(contribuyente.Nombre) }.OfType<string>());
        var personaFisica = string.Equals(contribuyente.TipoPersona, PersonaFisica, StringComparison.OrdinalIgnoreCase);

        // El nombre preferido depende del tipo de persona; si falta, se usa el otro disponible. Sin tipo informado se
        // trata como jurídica.
        var elegido = personaFisica
            ? (apellidoYNombre.Length > 0 ? apellidoYNombre : razonSocial)
            : razonSocial ?? (apellidoYNombre.Length > 0 ? apellidoYNombre : null);

        return Recortar(elegido, ReglasTexto.LongitudMaximaRazonSocial);
    }

    private static string? DomicilioDe(DomicilioArca? domicilio)
    {
        if (domicilio is null)
        {
            return null;
        }

        var partes = new[] { domicilio.Direccion, domicilio.Localidad, domicilio.Provincia }
            .Select(Limpiar)
            .OfType<string>();
        var texto = string.Join(", ", partes);

        return texto.Length == 0 ? null : Recortar(texto, ReglasTexto.LongitudMaximaDomicilio);
    }

    /// <summary>ARCA puede informar la Ñ y las tildes como entidades HTML (<c>&amp;#209;</c>).</summary>
    private static string? Limpiar(string? valor)
    {
        return string.IsNullOrWhiteSpace(valor) ? null : WebUtility.HtmlDecode(valor).Trim();
    }

    private static string? Recortar(string? valor, int longitudMaxima)
    {
        return valor is null || valor.Length <= longitudMaxima ? valor : valor[..longitudMaxima].TrimEnd();
    }

    /// <summary>Contribuyente aplanado tal como lo devuelve el sidecar (1 a 1 con el JSON, sin interpretación).</summary>
    internal sealed record ContribuyenteArca
    {
        [JsonPropertyName("tipoPersona")]
        public string? TipoPersona { get; init; }

        [JsonPropertyName("estadoClave")]
        public string? EstadoClave { get; init; }

        [JsonPropertyName("razonSocial")]
        public string? RazonSocial { get; init; }

        [JsonPropertyName("nombre")]
        public string? Nombre { get; init; }

        [JsonPropertyName("apellido")]
        public string? Apellido { get; init; }

        [JsonPropertyName("domicilioFiscal")]
        public DomicilioArca? DomicilioFiscal { get; init; }

        [JsonPropertyName("idImpuestosActivos")]
        public IReadOnlyList<int>? IdImpuestosActivos { get; init; }

        [JsonPropertyName("esMonotributista")]
        public bool EsMonotributista { get; init; }

        [JsonPropertyName("errores")]
        public IReadOnlyList<string>? Errores { get; init; }
    }

    internal sealed record DomicilioArca
    {
        [JsonPropertyName("direccion")]
        public string? Direccion { get; init; }

        [JsonPropertyName("localidad")]
        public string? Localidad { get; init; }

        [JsonPropertyName("codigoPostal")]
        public string? CodigoPostal { get; init; }

        [JsonPropertyName("provincia")]
        public string? Provincia { get; init; }
    }
}
