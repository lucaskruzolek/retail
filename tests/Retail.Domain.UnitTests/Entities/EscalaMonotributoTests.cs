using FluentAssertions;
using Retail.Domain.Entities;
using Retail.Domain.Exceptions;
using Retail.Domain.UnitTests.TestData;
using Retail.Domain.ValueObjects;
using Xunit;

namespace Retail.Domain.UnitTests.Entities;

public class EscalaMonotributoTests
{
    private static EscalaMonotributo Crear(
        decimal? porcentaje = 80m,
        string fuente = EscalasMonotributoDePrueba.Fuente,
        decimal precioMaximo = 1_000m,
        IEnumerable<ValoresCategoriaMonotributo>? categorias = null)
    {
        return EscalaMonotributo.Crear(
            EscalasMonotributoDePrueba.Vigencia,
            fuente,
            precioMaximo,
            porcentaje,
            categorias ?? EscalasMonotributoDePrueba.ValoresSinteticos());
    }

    /// <summary>Reemplaza los valores de una letra con una transformación.</summary>
    private static List<ValoresCategoriaMonotributo> Modificar(
        char letra,
        Func<ValoresCategoriaMonotributo, ValoresCategoriaMonotributo> cambio)
    {
        return EscalasMonotributoDePrueba.ValoresSinteticos()
            .Select(v => v.Letra == letra ? cambio(v) : v)
            .ToList();
    }

    [Fact]
    public void Crear_ConDatosValidos_ArmaLaEscalaConSusOnceCategoriasOrdenadas()
    {
        var escala = Crear();

        escala.VigenteDesde.Should().Be(EscalasMonotributoDePrueba.Vigencia);
        escala.Fuente.Should().Be(EscalasMonotributoDePrueba.Fuente);
        escala.PrecioUnitarioMaximo.Should().Be(1_000m);
        escala.PorcentajeComprasExclusion.Should().Be(80m);
        escala.Categorias.Select(c => c.Letra).Should().Equal("ABCDEFGHIJK".ToCharArray());
        escala.CategoriaMaxima.Letra.Should().Be('K');
    }

    [Fact]
    public void Crear_ConCategoriasDesordenadas_LasDevuelveOrdenadasPorLetra()
    {
        var desordenadas = EscalasMonotributoDePrueba.ValoresSinteticos();
        desordenadas.Reverse();

        var escala = Crear(categorias: desordenadas);

        escala.Categorias.Select(c => c.Letra).Should().Equal("ABCDEFGHIJK".ToCharArray());
    }

    [Fact]
    public void Crear_ConLosValoresRealesDeArca_CumpleLasInvariantes()
    {
        var escala = EscalaMonotributo.Crear(
            new DateOnly(2026, 8, 1),
            EscalasMonotributoDePrueba.Fuente,
            716_840.77m,
            80m,
            EscalasMonotributoDePrueba.ValoresReales());

        escala.Categorias.Should().HaveCount(11);
        escala.CategoriaMaxima.TopeIngresosAnuales.Should().Be(126_610_838.75m);
    }

    [Fact]
    public void Crear_SinPorcentajeDeCompras_LoDejaNulo()
    {
        var escala = Crear(porcentaje: null);

        escala.PorcentajeComprasExclusion.Should().BeNull();
    }

    [Fact]
    public void Crear_ConMenosDeOnceCategorias_LanzaDomainException()
    {
        var accion = () => Crear(categorias: EscalasMonotributoDePrueba.ValoresSinteticos().Take(10));

        accion.Should().Throw<DomainException>().WithMessage("*11*");
    }

    [Fact]
    public void Crear_ConMasDeOnceCategorias_LanzaDomainException()
    {
        var categorias = EscalasMonotributoDePrueba.ValoresSinteticos();
        categorias.Add(new ValoresCategoriaMonotributo('L', 1_200m, 120m, 12_000m, 600m));

        var accion = () => Crear(categorias: categorias);

        accion.Should().Throw<DomainException>().WithMessage("*11*");
    }

    [Fact]
    public void Crear_ConUnaLetraRepetida_LanzaDomainException()
    {
        var categorias = Modificar('K', v => v with { Letra = 'J' });

        var accion = () => Crear(categorias: categorias);

        accion.Should().Throw<DomainException>().WithMessage("*sin repetir*");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Crear_ConTopeDeIngresosNoPositivo_LanzaDomainException(int valor)
    {
        var categorias = Modificar('A', v => v with { TopeIngresos = valor });

        var accion = () => Crear(categorias: categorias);

        accion.Should().Throw<DomainException>().WithMessage("*mayores que cero*");
    }

    [Fact]
    public void Crear_ConSuperficieEnCero_LanzaDomainException()
    {
        var accion = () => Crear(categorias: Modificar('B', v => v with { SuperficieM2 = 0m }));

        accion.Should().Throw<DomainException>().WithMessage("*mayores que cero*");
    }

    [Fact]
    public void Crear_ConEnergiaEnCero_LanzaDomainException()
    {
        var accion = () => Crear(categorias: Modificar('B', v => v with { EnergiaKwh = 0m }));

        accion.Should().Throw<DomainException>().WithMessage("*mayores que cero*");
    }

    [Fact]
    public void Crear_ConAlquileresEnCero_LanzaDomainException()
    {
        var accion = () => Crear(categorias: Modificar('B', v => v with { Alquileres = 0m }));

        accion.Should().Throw<DomainException>().WithMessage("*mayores que cero*");
    }

    [Fact]
    public void Crear_ConTopeDeIngresosDecreciente_LanzaDomainException()
    {
        var accion = () => Crear(categorias: Modificar('E', v => v with { TopeIngresos = 399m }));

        accion.Should().Throw<DomainException>().WithMessage("*tope de ingresos*E*");
    }

    [Fact]
    public void Crear_ConSuperficieDecreciente_LanzaDomainException()
    {
        var accion = () => Crear(categorias: Modificar('E', v => v with { SuperficieM2 = 39m }));

        accion.Should().Throw<DomainException>().WithMessage("*superficie*E*");
    }

    [Fact]
    public void Crear_ConEnergiaDecreciente_LanzaDomainException()
    {
        var accion = () => Crear(categorias: Modificar('E', v => v with { EnergiaKwh = 3_999m }));

        accion.Should().Throw<DomainException>().WithMessage("*energía*E*");
    }

    [Fact]
    public void Crear_ConAlquileresDecrecientes_LanzaDomainException()
    {
        var accion = () => Crear(categorias: Modificar('E', v => v with { Alquileres = 199m }));

        accion.Should().Throw<DomainException>().WithMessage("*alquileres*E*");
    }

    [Fact]
    public void Crear_ConValoresIgualesALosDeLaCategoriaAnterior_LosAcepta()
    {
        // ARCA publica alquileres repetidos (A = B): no decreciente permite la igualdad.
        var categorias = Modificar('B', v => v with { Alquileres = 50m });

        var accion = () => Crear(categorias: categorias);

        accion.Should().NotThrow();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.99)]
    [InlineData(101)]
    public void Crear_ConPorcentajeFueraDeRango_LanzaDomainException(double porcentaje)
    {
        var accion = () => Crear(porcentaje: (decimal)porcentaje);

        accion.Should().Throw<DomainException>().WithMessage("*entre 1 y 100*");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    public void Crear_ConPorcentajeEnLosExtremos_LoAcepta(int porcentaje)
    {
        var escala = Crear(porcentaje: porcentaje);

        escala.PorcentajeComprasExclusion.Should().Be(porcentaje);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Crear_ConFuenteVacia_LanzaDomainException(string fuente)
    {
        var accion = () => Crear(fuente: fuente);

        accion.Should().Throw<DomainException>().WithMessage("*fuente*");
    }

    [Fact]
    public void Crear_ConFuenteDe501Caracteres_LanzaDomainException()
    {
        var accion = () => Crear(fuente: new string('x', 501));

        accion.Should().Throw<DomainException>().WithMessage("*500*");
    }

    [Fact]
    public void Crear_ConPrecioMaximoEnCero_LanzaDomainException()
    {
        var accion = () => Crear(precioMaximo: 0m);

        accion.Should().Throw<DomainException>().WithMessage("*precio unitario*");
    }

    [Fact]
    public void ObtenerCategoria_ConUnaLetraDeLaEscala_DevuelveSusValores()
    {
        var escala = Crear();

        var categoria = escala.ObtenerCategoria('C');

        categoria.TopeIngresosAnuales.Should().Be(300m);
        categoria.SuperficieMaximaM2.Should().Be(30m);
        categoria.EnergiaMaximaKwh.Should().Be(3_000m);
        categoria.AlquileresMaximosAnuales.Should().Be(150m);
    }

    [Fact]
    public void ObtenerCategoria_ConUnaLetraAjena_LanzaDomainException()
    {
        var escala = Crear();

        var accion = () => escala.ObtenerCategoria('Z');

        accion.Should().Throw<DomainException>();
    }

    [Fact]
    public void ActualizarValores_ConDatosValidos_CambiaLosValoresYConservaLaVigencia()
    {
        var escala = Crear();
        var nuevos = EscalasMonotributoDePrueba.ValoresSinteticos()
            .Select(v => v with { TopeIngresos = v.TopeIngresos * 2 })
            .ToList();

        escala.ActualizarValores("Otra fuente", 2_000m, null, nuevos);

        escala.VigenteDesde.Should().Be(EscalasMonotributoDePrueba.Vigencia);
        escala.Fuente.Should().Be("Otra fuente");
        escala.PrecioUnitarioMaximo.Should().Be(2_000m);
        escala.PorcentajeComprasExclusion.Should().BeNull();
        escala.ObtenerCategoria('A').TopeIngresosAnuales.Should().Be(200m);
        escala.CategoriaMaxima.TopeIngresosAnuales.Should().Be(2_200m);
        escala.Categorias.Should().HaveCount(11);
    }

    [Fact]
    public void ActualizarValores_ConUnaInvarianteRota_LanzaDomainExceptionSinCambiarNada()
    {
        var escala = Crear();
        var invalidos = Modificar('K', v => v with { TopeIngresos = 1m });

        var accion = () => escala.ActualizarValores("Otra fuente", 2_000m, 50m, invalidos);

        accion.Should().Throw<DomainException>();
        escala.Fuente.Should().Be(EscalasMonotributoDePrueba.Fuente);
        escala.PrecioUnitarioMaximo.Should().Be(1_000m);
        escala.PorcentajeComprasExclusion.Should().Be(80m);
        escala.CategoriaMaxima.TopeIngresosAnuales.Should().Be(1_100m);
    }

    [Theory]
    [InlineData('A', true)]
    [InlineData('K', true)]
    [InlineData('L', false)]
    [InlineData('a', false)]
    public void EsLetraValida_SegunLaLetra_DevuelveSiEstaEntreAyK(char letra, bool esperado)
    {
        EscalaMonotributo.EsLetraValida(letra).Should().Be(esperado);
    }
}
