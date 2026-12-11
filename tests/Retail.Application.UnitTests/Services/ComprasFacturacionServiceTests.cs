using FluentAssertions;
using FluentValidation;
using NSubstitute;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.DTOs.Monotributo.Consultas;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Services;
using Retail.Application.UnitTests.TestData;
using Retail.Application.Validators.Monotributo;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.Application.UnitTests.Services;

/// <summary>
/// "Compras y facturación" (MM-27). El reloj marca el 15/10/2026 (hora argentina). La escala de prueba tiene tope
/// 1.000 × n para la categoría de la posición n, así que la C tiene 3.000.
/// </summary>
public class ComprasFacturacionServiceTests
{
    private const int IdGerente = 1;
    private const int IdCajero = 2;

    private readonly IMonotributoQueryService _consultas = Substitute.For<IMonotributoQueryService>();
    private readonly IRepository<ConfiguracionComercial> _configuraciones = Substitute.For<IRepository<ConfiguracionComercial>>();
    private readonly IRepository<Usuario> _usuarios = Substitute.For<IRepository<Usuario>>();
    private readonly ComprasFacturacionService _sut;

    public ComprasFacturacionServiceTests()
    {
        RegistrarUsuario(IdGerente, RolUsuarioEnum.Gerente);
        RegistrarUsuario(IdCajero, RolUsuarioEnum.Cajero);

        var reloj = RelojDePrueba.EnQuinceDeOctubre();
        _sut = new ComprasFacturacionService(
            _consultas,
            _configuraciones,
            _usuarios,
            new FiltroComprasFacturacionValidator(reloj),
            reloj);
    }

    private void RegistrarUsuario(int id, RolUsuarioEnum rol)
    {
        var nombre = rol == RolUsuarioEnum.Gerente ? "gerente" : "cajero";
        var email = rol == RolUsuarioEnum.Gerente ? "gerente@libreria.com" : null;
        var usuario = Usuario.Crear(nombre, "Juan", "Pérez", "hash", rol, email);
        usuario.Id = id;
        _usuarios.GetByIdAsync(id, false, Arg.Any<CancellationToken>()).Returns(usuario);
    }

    private void DeclararCategoria(char letra)
    {
        var configuracion = new ConfiguracionComercial { Id = ConfiguracionComercial.IdUnico };
        configuracion.CambiarPerfilMonotributo(letra);
        _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, Arg.Any<CancellationToken>()).Returns(configuracion);
    }

    private void RegistrarImportes(IReadOnlyList<ImporteDiarioFila> facturado, IReadOnlyList<ImporteDiarioFila> compras)
    {
        _consultas.FacturadoPorDiaAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(facturado);
        _consultas.ComprasPorDiaAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Compra.TipoFactura, Arg.Any<CancellationToken>())
            .Returns(compras);
    }

    private static FiltroComprasFacturacionDto Filtro(
        ModoAcumulacionEnum modo = ModoAcumulacionEnum.PorPeriodo,
        int mesesVentana = 12,
        bool incluirRemitos = false,
        decimal umbral = 100m)
    {
        return new FiltroComprasFacturacionDto
        {
            Desde = new DateOnly(2026, 8, 1),
            Hasta = new DateOnly(2026, 9, 30),
            Modo = modo,
            MesesVentana = mesesVentana,
            IncluirRemitos = incluirRemitos,
            UmbralPorcentaje = umbral
        };
    }

    [Fact]
    public async Task ObtenerAsync_PorUnNoGerente_LanzaOperacionNoAutorizadaSinConsultar()
    {
        var accion = () => _sut.ObtenerAsync(IdCajero, Filtro());

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
        await _consultas.DidNotReceiveWithAnyArgs().FacturadoPorDiaAsync(default, default, default);
    }

    [Fact]
    public async Task ObtenerAsync_ConUmbralInvalido_LanzaValidationExceptionSinConsultar()
    {
        var accion = () => _sut.ObtenerAsync(IdGerente, Filtro(umbral: 0m));

        await accion.Should().ThrowAsync<ValidationException>();
        await _consultas.DidNotReceiveWithAnyArgs().FacturadoPorDiaAsync(default, default, default);
    }

    [Fact]
    public async Task ObtenerAsync_PorPeriodo_ArmaLosMesesYLosTotales()
    {
        RegistrarImportes(
            [new(new DateOnly(2026, 8, 10), 1_000m), new(new DateOnly(2026, 9, 10), 2_000m)],
            [new(new DateOnly(2026, 8, 12), 1_500m), new(new DateOnly(2026, 9, 12), 500m)]);

        var resultado = await _sut.ObtenerAsync(IdGerente, Filtro());

        resultado.Filas.Should().HaveCount(2);
        resultado.Filas[0].Estado.Should().Be(EstadoRelacionComprasEnum.SuperaUmbral);
        resultado.Filas[1].Estado.Should().Be(EstadoRelacionComprasEnum.Ok);
        resultado.TotalFacturado.Should().Be(3_000m);
        resultado.TotalComprasFacturadas.Should().Be(2_000m);
        resultado.RelacionTotal.Should().Be(66.67m);
        resultado.EstadoTotal.Should().Be(EstadoRelacionComprasEnum.Ok);
        resultado.PeriodosConAlerta.Should().Be(1);
        resultado.TopeCategoriaDeclarada.Should().BeNull("el tope solo es referencia con la ventana móvil de 12 meses");
        resultado.GeneradoEl.Should().Be(new DateTime(2026, 10, 15, 12, 0, 0));
    }

    [Fact]
    public async Task ObtenerAsync_SinRemitos_ConsultaSoloLasFacturas()
    {
        RegistrarImportes([], []);

        await _sut.ObtenerAsync(IdGerente, Filtro());

        await _consultas.Received(1).ComprasPorDiaAsync(new DateOnly(2026, 8, 1), new DateOnly(2026, 9, 30), Compra.TipoFactura, Arg.Any<CancellationToken>());
        await _consultas.DidNotReceive().ComprasPorDiaAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Compra.TipoRemito, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ObtenerAsync_ConRemitos_LosConsultaAparteYLosTotaliza()
    {
        RegistrarImportes([new(new DateOnly(2026, 8, 10), 1_000m)], []);
        _consultas.ComprasPorDiaAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Compra.TipoRemito, Arg.Any<CancellationToken>())
            .Returns([new ImporteDiarioFila(new DateOnly(2026, 8, 11), 700m)]);

        var resultado = await _sut.ObtenerAsync(IdGerente, Filtro(incluirRemitos: true));

        resultado.TotalRemitos.Should().Be(700m);
        resultado.TotalComprasFacturadas.Should().Be(0m, "los remitos no son compras facturadas");
    }

    [Fact]
    public async Task ObtenerAsync_VentanaMovilDe12ConCategoriaDeclarada_ConsultaDesdeOnceMesesAntesYDevuelveElTope()
    {
        DeclararCategoria('C');
        var escala = EscalaMonotributoDePrueba.Crear(7, new DateOnly(2026, 8, 1));
        _consultas.ObtenerEscalaVigenteAsync(new DateOnly(2026, 9, 30), Arg.Any<CancellationToken>()).Returns(escala);
        RegistrarImportes([], []);

        var resultado = await _sut.ObtenerAsync(IdGerente, Filtro(modo: ModoAcumulacionEnum.VentanaMovil));

        resultado.CategoriaDeclarada.Should().Be('C');
        resultado.TopeCategoriaDeclarada.Should().Be(3_000m);
        await _consultas.Received(1).FacturadoPorDiaAsync(new DateOnly(2025, 9, 1), new DateOnly(2026, 9, 30), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ObtenerAsync_VentanaMovilDe6_NoDevuelveElTope()
    {
        DeclararCategoria('C');
        RegistrarImportes([], []);

        var resultado = await _sut.ObtenerAsync(IdGerente, Filtro(modo: ModoAcumulacionEnum.VentanaMovil, mesesVentana: 6));

        resultado.TopeCategoriaDeclarada.Should().BeNull("solo la ventana de 12 meses coincide con la de ARCA");
        await _consultas.DidNotReceiveWithAnyArgs().ObtenerEscalaVigenteAsync(default, default);
    }
}
