using FluentAssertions;
using Retail.Domain.Common;
using Retail.Domain.Enums;
using Xunit;
using static Retail.Infrastructure.ExternalServices.ArcaSdk.TraductorPadronArca;

namespace Retail.Infrastructure.IntegrationTests;

/// <summary>
/// Reglas de interpretación del padrón de ARCA (Módulo 5.6): condición de IVA con su precedencia (PA-05), razón social
/// y domicilio (PA-06), estado de la clave y advertencias.
/// </summary>
public class TraductorPadronArcaTests
{
    [Fact]
    public void Traducir_Monotributista_RetornaMonotributo()
    {
        var (datos, _) = Traducir(Contribuyente(esMonotributista: true));

        datos.CondicionIva.Should().Be(CondicionIvaEnum.Monotributo);
    }

    [Fact]
    public void Traducir_MonotributistaConImpuestoIva_GanaElMonotributo()
    {
        var (datos, _) = Traducir(Contribuyente(esMonotributista: true, impuestos: [ImpuestoIva]));

        datos.CondicionIva.Should().Be(CondicionIvaEnum.Monotributo);
    }

    [Fact]
    public void Traducir_ConImpuestoIva_RetornaResponsableInscripto()
    {
        var (datos, _) = Traducir(Contribuyente(impuestos: [10, ImpuestoIva]));

        datos.CondicionIva.Should().Be(CondicionIvaEnum.ResponsableInscripto);
    }

    [Fact]
    public void Traducir_ConIvaYIvaExento_GanaElIva()
    {
        var (datos, _) = Traducir(Contribuyente(impuestos: [ImpuestoIvaExento, ImpuestoIva]));

        datos.CondicionIva.Should().Be(CondicionIvaEnum.ResponsableInscripto);
    }

    [Fact]
    public void Traducir_ConImpuestoIvaExento_RetornaExento()
    {
        var (datos, _) = Traducir(Contribuyente(impuestos: [ImpuestoIvaExento]));

        datos.CondicionIva.Should().Be(CondicionIvaEnum.Exento);
    }

    [Fact]
    public void Traducir_SinImpuestosDeIvaNiMonotributo_RetornaConsumidorFinal()
    {
        var (datos, _) = Traducir(Contribuyente(impuestos: [10, 11]));

        datos.CondicionIva.Should().Be(CondicionIvaEnum.ConsumidorFinal);
    }

    [Fact]
    public void Traducir_ImpuestosNulos_RetornaConsumidorFinal()
    {
        var (datos, _) = Traducir(new ContribuyenteArca { IdImpuestosActivos = null });

        datos.CondicionIva.Should().Be(CondicionIvaEnum.ConsumidorFinal);
    }

    [Theory]
    [InlineData("JURIDICA")]
    [InlineData("juridica")]
    public void Traducir_PersonaJuridica_UsaLaRazonSocial(string tipo)
    {
        var (datos, _) = Traducir(Contribuyente(tipo: tipo, razonSocial: "LIBRERIA EJEMPLO SRL"));

        datos.RazonSocialONombre.Should().Be("LIBRERIA EJEMPLO SRL");
    }

    [Theory]
    [InlineData("FISICA")]
    [InlineData("fisica")]
    public void Traducir_PersonaFisica_UsaApellidoComaNombre(string tipo)
    {
        var (datos, _) = Traducir(Contribuyente(tipo: tipo, apellido: "PEREZ GOMEZ", nombre: "MARIA LAURA"));

        datos.RazonSocialONombre.Should().Be("PEREZ GOMEZ, MARIA LAURA");
    }

    [Theory]
    [InlineData("PEREZ", null, "PEREZ")]
    [InlineData(null, "MARIA", "MARIA")]
    public void Traducir_PersonaFisicaConSoloUnNombre_UsaElQueHay(string? apellido, string? nombre, string esperado)
    {
        var (datos, _) = Traducir(Contribuyente(tipo: "FISICA", apellido: apellido, nombre: nombre));

        datos.RazonSocialONombre.Should().Be(esperado);
    }

    [Fact]
    public void Traducir_PersonaFisicaSinNombreConRazonSocial_UsaLaRazonSocial()
    {
        var (datos, _) = Traducir(Contribuyente(tipo: "FISICA", razonSocial: "PEREZ MARIA"));

        datos.RazonSocialONombre.Should().Be("PEREZ MARIA");
    }

    [Fact]
    public void Traducir_PersonaJuridicaSinRazonSocialConNombre_UsaApellidoComaNombre()
    {
        var (datos, _) = Traducir(Contribuyente(tipo: "JURIDICA", apellido: "PEREZ", nombre: "MARIA"));

        datos.RazonSocialONombre.Should().Be("PEREZ, MARIA");
    }

    [Fact]
    public void Traducir_SinNombreNiRazonSocial_RetornaNuloConAdvertencia()
    {
        var (datos, advertencias) = Traducir(Contribuyente(tipo: "FISICA"));

        datos.RazonSocialONombre.Should().BeNull();
        advertencias.Should().Contain("ARCA no informó el nombre ni la razón social.");
    }

    [Fact]
    public void Traducir_NombreMasLargoQueElMaximo_LoRecorta()
    {
        var (datos, _) = Traducir(Contribuyente(tipo: "JURIDICA", razonSocial: new string('A', ReglasTexto.LongitudMaximaRazonSocial + 20)));

        datos.RazonSocialONombre.Should().HaveLength(ReglasTexto.LongitudMaximaRazonSocial);
    }

    [Fact]
    public void Traducir_DomicilioCompleto_ArmaDireccionLocalidadProvincia()
    {
        var (datos, _) = Traducir(Contribuyente(domicilio: new DomicilioArca
        {
            Direccion = "SAN MARTIN 456",
            Localidad = "CORDOBA",
            CodigoPostal = "5000",
            Provincia = "CORDOBA"
        }));

        datos.DomicilioFiscal.Should().Be("SAN MARTIN 456, CORDOBA, CORDOBA");
    }

    [Fact]
    public void Traducir_DomicilioConPartesFaltantes_LasOmite()
    {
        var (datos, _) = Traducir(Contribuyente(domicilio: new DomicilioArca
        {
            Direccion = "SAN MARTIN 456",
            Localidad = " ",
            Provincia = "CORDOBA"
        }));

        datos.DomicilioFiscal.Should().Be("SAN MARTIN 456, CORDOBA");
    }

    [Fact]
    public void Traducir_SinDomicilio_RetornaNulo()
    {
        var (datos, _) = Traducir(Contribuyente(domicilio: null));

        datos.DomicilioFiscal.Should().BeNull();
    }

    [Fact]
    public void Traducir_DomicilioVacio_RetornaNulo()
    {
        var (datos, _) = Traducir(Contribuyente(domicilio: new DomicilioArca { Direccion = string.Empty, Localidad = null }));

        datos.DomicilioFiscal.Should().BeNull();
    }

    [Fact]
    public void Traducir_DomicilioMasLargoQueElMaximo_LoRecorta()
    {
        var (datos, _) = Traducir(Contribuyente(domicilio: new DomicilioArca { Direccion = new string('B', ReglasTexto.LongitudMaximaDomicilio + 30) }));

        datos.DomicilioFiscal.Should().HaveLength(ReglasTexto.LongitudMaximaDomicilio);
    }

    [Fact]
    public void Traducir_TextoConEntidadesHtml_LasDecodifica()
    {
        var (datos, _) = Traducir(Contribuyente(
            razonSocial: "PE&#209;A SRL",
            domicilio: new DomicilioArca { Direccion = "ESPA&#209;A 1328", Localidad = "CORRIENTES" }));

        datos.RazonSocialONombre.Should().Be("PEÑA SRL");
        datos.DomicilioFiscal.Should().Be("ESPAÑA 1328, CORRIENTES");
    }

    [Theory]
    [InlineData("ACTIVO")]
    [InlineData("activo")]
    public void Traducir_ClaveActiva_NoAgregaAdvertencia(string estado)
    {
        var (datos, advertencias) = Traducir(Contribuyente(estadoClave: estado, razonSocial: "X SRL"));

        datos.ClaveActiva.Should().BeTrue();
        advertencias.Should().BeEmpty();
    }

    [Fact]
    public void Traducir_ClaveInactiva_AdvierteConElEstado()
    {
        var (datos, advertencias) = Traducir(Contribuyente(estadoClave: "INACTIVO", razonSocial: "X SRL"));

        datos.ClaveActiva.Should().BeFalse();
        advertencias.Should().Equal("La clave fiscal del contribuyente no está activa (estado: INACTIVO).");
    }

    [Fact]
    public void Traducir_ClaveSinEstado_AdvierteSinEstadoInformado()
    {
        var (datos, advertencias) = Traducir(Contribuyente(estadoClave: null, razonSocial: "X SRL"));

        datos.ClaveActiva.Should().BeFalse();
        advertencias.Should().Equal("La clave fiscal del contribuyente no está activa (sin estado informado).");
    }

    [Fact]
    public void Traducir_ConErroresDelSidecar_LosPasaComoAdvertencias()
    {
        var (_, advertencias) = Traducir(Contribuyente(razonSocial: "X SRL", errores: ["Inscripción incompleta", "Otro aviso"]));

        advertencias.Should().Equal("Inscripción incompleta", "Otro aviso");
    }

    private static ContribuyenteArca Contribuyente(
        string? tipo = "JURIDICA",
        string? estadoClave = "ACTIVO",
        string? razonSocial = null,
        string? nombre = null,
        string? apellido = null,
        DomicilioArca? domicilio = null,
        int[]? impuestos = null,
        bool esMonotributista = false,
        string[]? errores = null)
    {
        return new ContribuyenteArca
        {
            TipoPersona = tipo,
            EstadoClave = estadoClave,
            RazonSocial = razonSocial,
            Nombre = nombre,
            Apellido = apellido,
            DomicilioFiscal = domicilio,
            IdImpuestosActivos = impuestos ?? [],
            EsMonotributista = esMonotributista,
            Errores = errores ?? []
        };
    }
}
