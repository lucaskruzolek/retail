using FluentAssertions;
using FluentValidation;
using NSubstitute;
using Retail.Application.DTOs.Monotributo;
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
/// Administración de la escala del monotributo (Módulo 5.7, MM-02 a MM-05): solo el Gerente; copiar la vigente para
/// editar; actualizar valores con validación de frontera e invariantes del dominio.
/// </summary>
public class EscalaMonotributoServiceTests
{
    private const int IdGerente = 1;
    private const int IdCajero = 2;

    private static readonly DateOnly Vigencia = new(2026, 8, 1);

    private readonly IMonotributoQueryService _consultas = Substitute.For<IMonotributoQueryService>();
    private readonly IRepository<EscalaMonotributo> _escalas = Substitute.For<IRepository<EscalaMonotributo>>();
    private readonly IRepository<Usuario> _usuarios = Substitute.For<IRepository<Usuario>>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly EscalaMonotributoService _sut;

    public EscalaMonotributoServiceTests()
    {
        RegistrarUsuario(IdGerente, RolUsuarioEnum.Gerente);
        RegistrarUsuario(IdCajero, RolUsuarioEnum.Cajero);

        // 15/10/2026 12:00 hora argentina
        var reloj = RelojDePrueba.EnQuinceDeOctubre();
        _sut = new EscalaMonotributoService(
            _consultas,
            _escalas,
            _usuarios,
            _unitOfWork,
            new ActualizarEscalaMonotributoDtoValidator(),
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

    private EscalaMonotributo RegistrarVigente()
    {
        var vigente = EscalaMonotributoDePrueba.Crear(7, Vigencia);
        _consultas.ObtenerEscalaVigenteAsync(new DateOnly(2026, 10, 15), Arg.Any<CancellationToken>()).Returns(vigente);
        _consultas.ListarEscalasAsync(Arg.Any<CancellationToken>()).Returns([vigente]);
        return vigente;
    }

    private static ActualizarEscalaMonotributoDto Actualizacion(decimal precioMaximo = 9_000m)
    {
        return new ActualizarEscalaMonotributoDto
        {
            Fuente = "https://arca.gob.ar/nueva",
            PrecioUnitarioMaximo = precioMaximo,
            PorcentajeComprasExclusion = null,
            Categorias = EscalaMonotributoDePrueba.Categorias()
        };
    }

    [Fact]
    public async Task ObtenerVigenteAsync_PorUnNoGerente_LanzaOperacionNoAutorizada()
    {
        var accion = () => _sut.ObtenerVigenteAsync(IdCajero);

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
    }

    [Fact]
    public async Task ObtenerVigenteAsync_ConEscala_LaDevuelveConSusOnceCategorias()
    {
        RegistrarVigente();

        var dto = await _sut.ObtenerVigenteAsync(IdGerente);

        dto.Should().NotBeNull();
        dto!.VigenteDesde.Should().Be(Vigencia);
        dto.PrecioUnitarioMaximo.Should().Be(EscalaMonotributoDePrueba.PrecioUnitarioMaximo);
        dto.Categorias.Should().HaveCount(11);
        dto.Categorias[0].Letra.Should().Be('A');
        dto.Categorias[10].TopeIngresos.Should().Be(EscalaMonotributoDePrueba.TopeK);
    }

    [Fact]
    public async Task ObtenerVigenteAsync_SinEscala_DevuelveNull()
    {
        var dto = await _sut.ObtenerVigenteAsync(IdGerente);

        dto.Should().BeNull();
    }

    [Fact]
    public async Task ListarAsync_PorUnNoGerente_LanzaOperacionNoAutorizada()
    {
        var accion = () => _sut.ListarAsync(IdCajero);

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
    }

    [Fact]
    public async Task ListarAsync_ConEscalas_LasMapeaEnElOrdenDelPuerto()
    {
        var reciente = EscalaMonotributoDePrueba.Crear(8, new DateOnly(2027, 2, 1));
        var antigua = EscalaMonotributoDePrueba.Crear(7, Vigencia);
        _consultas.ListarEscalasAsync(Arg.Any<CancellationToken>()).Returns([reciente, antigua]);

        var escalas = await _sut.ListarAsync(IdGerente);

        escalas.Select(e => e.Id).Should().Equal(8, 7);
    }

    [Fact]
    public async Task CrearDesdeVigenteAsync_ConFechaPosterior_CopiaLosValoresYGuarda()
    {
        RegistrarVigente();

        var dto = await _sut.CrearDesdeVigenteAsync(IdGerente, new DateOnly(2027, 2, 1));

        dto.VigenteDesde.Should().Be(new DateOnly(2027, 2, 1));
        dto.Fuente.Should().Be("Copia de la escala vigente desde 01/08/2026");
        dto.PrecioUnitarioMaximo.Should().Be(EscalaMonotributoDePrueba.PrecioUnitarioMaximo);
        dto.PorcentajeComprasExclusion.Should().Be(80m);
        dto.Categorias.Should().BeEquivalentTo(EscalaMonotributoDePrueba.Categorias());
        await _escalas.Received(1).AddAsync(
            Arg.Is<EscalaMonotributo>(e => e.VigenteDesde == new DateOnly(2027, 2, 1)),
            Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(2026, 8, 1)]
    [InlineData(2026, 7, 31)]
    public async Task CrearDesdeVigenteAsync_ConFechaNoPosteriorALaVigente_LanzaDomainExceptionSinGuardar(int anio, int mes, int dia)
    {
        RegistrarVigente();

        var accion = () => _sut.CrearDesdeVigenteAsync(IdGerente, new DateOnly(anio, mes, dia));

        await accion.Should().ThrowAsync<DomainException>().WithMessage("*posterior*");
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task CrearDesdeVigenteAsync_ConUnaEscalaYaExistenteEnEsaFecha_LanzaDomainExceptionSinGuardar()
    {
        var vigente = RegistrarVigente();
        var futura = EscalaMonotributoDePrueba.Crear(9, new DateOnly(2027, 2, 1));
        _consultas.ListarEscalasAsync(Arg.Any<CancellationToken>()).Returns([futura, vigente]);

        var accion = () => _sut.CrearDesdeVigenteAsync(IdGerente, new DateOnly(2027, 2, 1));

        await accion.Should().ThrowAsync<DomainException>().WithMessage("*Ya existe*");
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task CrearDesdeVigenteAsync_SinEscalaVigente_LanzaDomainException()
    {
        var accion = () => _sut.CrearDesdeVigenteAsync(IdGerente, new DateOnly(2027, 2, 1));

        await accion.Should().ThrowAsync<DomainException>().WithMessage("*No hay una escala vigente*");
    }

    [Fact]
    public async Task CrearDesdeVigenteAsync_PorUnNoGerente_LanzaOperacionNoAutorizadaSinGuardar()
    {
        RegistrarVigente();

        var accion = () => _sut.CrearDesdeVigenteAsync(IdCajero, new DateOnly(2027, 2, 1));

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task ActualizarAsync_ConDatosValidos_ReemplazaLosValoresYGuarda()
    {
        var escala = EscalaMonotributoDePrueba.Crear(7, Vigencia);
        _escalas.GetByIdWithIncludesAsync(7, Arg.Any<CancellationToken>(), Arg.Any<System.Linq.Expressions.Expression<Func<EscalaMonotributo, object>>[]>())
            .Returns(escala);

        var dto = await _sut.ActualizarAsync(IdGerente, 7, Actualizacion(precioMaximo: 9_000m));

        escala.PrecioUnitarioMaximo.Should().Be(9_000m);
        escala.PorcentajeComprasExclusion.Should().BeNull();
        escala.Fuente.Should().Be("https://arca.gob.ar/nueva");
        escala.VigenteDesde.Should().Be(Vigencia, "la fecha de vigencia no se edita");
        dto.PrecioUnitarioMaximo.Should().Be(9_000m);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarAsync_ConEscalaInexistente_LanzaDomainException()
    {
        var accion = () => _sut.ActualizarAsync(IdGerente, 99, Actualizacion());

        await accion.Should().ThrowAsync<DomainException>().WithMessage("*no existe*");
    }

    [Fact]
    public async Task ActualizarAsync_ConDatosInvalidos_LanzaValidationExceptionSinBuscarNiGuardar()
    {
        var accion = () => _sut.ActualizarAsync(IdGerente, 7, Actualizacion(precioMaximo: 0m));

        await accion.Should().ThrowAsync<ValidationException>();
        await _escalas.DidNotReceiveWithAnyArgs().GetByIdWithIncludesAsync(default, default, default!);
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task ActualizarAsync_ConTopesDecrecientes_LanzaDomainExceptionDelDominioSinGuardar()
    {
        var escala = EscalaMonotributoDePrueba.Crear(7, Vigencia);
        _escalas.GetByIdWithIncludesAsync(7, Arg.Any<CancellationToken>(), Arg.Any<System.Linq.Expressions.Expression<Func<EscalaMonotributo, object>>[]>())
            .Returns(escala);
        var categorias = EscalaMonotributoDePrueba.Categorias().ToList();
        categorias[5] = categorias[5] with { TopeIngresos = 100m };

        var accion = () => _sut.ActualizarAsync(IdGerente, 7, Actualizacion() with { Categorias = categorias });

        await accion.Should().ThrowAsync<DomainException>();
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task ActualizarAsync_PorUnNoGerente_LanzaOperacionNoAutorizada()
    {
        var accion = () => _sut.ActualizarAsync(IdCajero, 7, Actualizacion());

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
    }
}
