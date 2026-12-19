using FluentAssertions;
using FluentValidation;
using NSubstitute;
using Retail.Application.DTOs.Gastos;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Services;
using Retail.Application.UnitTests.TestData;
using Retail.Application.Validators.Gastos;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.Application.UnitTests.Services;

public class GastoServiceTests
{
    private const int IdGerente = 1;
    private const int IdCajero = 2;
    private const int IdProveedor = 7;

    private readonly IRepository<Gasto> _gastos = Substitute.For<IRepository<Gasto>>();
    private readonly IRepository<Proveedor> _proveedores = Substitute.For<IRepository<Proveedor>>();
    private readonly IRepository<Usuario> _usuarios = Substitute.For<IRepository<Usuario>>();
    private readonly IGastoQueryService _consultas = Substitute.For<IGastoQueryService>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly GastoService _sut;

    public GastoServiceTests()
    {
        RegistrarUsuario(IdGerente, RolUsuarioEnum.Gerente);
        RegistrarUsuario(IdCajero, RolUsuarioEnum.Cajero);

        var proveedor = ProveedoresDePrueba.ConId(IdProveedor, Proveedor.Crear("Edenor S.A.", "30-11111111-8"));
        _proveedores.GetByIdAsync(IdProveedor, Arg.Any<CancellationToken>()).Returns(proveedor);

        _sut = new GastoService(
            _gastos,
            _proveedores,
            _usuarios,
            _consultas,
            _unitOfWork,
            new DatosGastoValidator(),
            new FiltroGastosValidator());
    }

    private void RegistrarUsuario(int id, RolUsuarioEnum rol)
    {
        var nombre = rol == RolUsuarioEnum.Gerente ? "gerente" : "cajero";
        var email = rol == RolUsuarioEnum.Gerente ? "gerente@libreria.com" : null;
        var usuario = Usuario.Crear(nombre, "Juan", "Pérez", "hash", rol, email);
        usuario.Id = id;
        _usuarios.GetByIdAsync(id, false, Arg.Any<CancellationToken>()).Returns(usuario);
    }

    private static DatosGastoDto Datos(
        string tipo = "FACTURA",
        string? numero = "0001-00000123",
        int? idProveedor = IdProveedor)
    {
        return new DatosGastoDto
        {
            FechaEmision = DateTime.UtcNow.AddDays(-1),
            Monto = 15000m,
            Categoria = CategoriaGastoEnum.ServiciosPublicos,
            Descripcion = "Luz de noviembre",
            TipoComprobante = tipo,
            NumeroComprobante = numero,
            IdProveedor = idProveedor
        };
    }

    private static Gasto UnGastoGuardado(int id)
    {
        var gasto = Gasto.Registrar(
            IdGerente, DateTime.UtcNow.AddDays(-1), 500m, CategoriaGastoEnum.Insumos, "Tinta", Compra.TipoRemito, null);
        gasto.Id = id;
        return gasto;
    }

    // ── Registrar ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task RegistrarAsync_GerenteConDatosValidos_GuardaElGastoYDevuelveSuDto()
    {
        var resultado = await _sut.RegistrarAsync(IdGerente, Datos());

        await _gastos.Received(1).AddAsync(
            Arg.Is<Gasto>(g => g.IdUsuario == IdGerente && g.Monto == 15000m && g.IdProveedor == IdProveedor),
            Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        resultado.Descripcion.Should().Be("Luz de noviembre");
        resultado.ProveedorRazonSocial.Should().Be("Edenor S.A.");
    }

    [Fact]
    public async Task RegistrarAsync_SinProveedor_NoConsultaProveedores()
    {
        var resultado = await _sut.RegistrarAsync(IdGerente, Datos(tipo: "REMITO", numero: null, idProveedor: null));

        resultado.IdProveedor.Should().BeNull();
        resultado.ProveedorRazonSocial.Should().BeNull();
        await _proveedores.DidNotReceiveWithAnyArgs().GetByIdAsync(default, default);
    }

    [Fact]
    public async Task RegistrarAsync_ActorQueNoEsGerente_LanzaOperacionNoAutorizada()
    {
        var act = () => _sut.RegistrarAsync(IdCajero, Datos());

        await act.Should().ThrowAsync<OperacionNoAutorizadaException>();
        await _gastos.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task RegistrarAsync_FacturaSinNumero_LanzaValidationExceptionYNoGuarda()
    {
        var act = () => _sut.RegistrarAsync(IdGerente, Datos(numero: null));

        await act.Should().ThrowAsync<ValidationException>().WithMessage("*número*");
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task RegistrarAsync_ProveedorInexistente_LanzaDomainException()
    {
        var act = () => _sut.RegistrarAsync(IdGerente, Datos(idProveedor: 99));

        await act.Should().ThrowAsync<DomainException>().WithMessage("*proveedor*");
    }

    [Fact]
    public async Task RegistrarAsync_ComprobanteDuplicado_LanzaDomainException()
    {
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns<int>(_ => throw new RestriccionDeUnicidadException());

        var act = () => _sut.RegistrarAsync(IdGerente, Datos());

        await act.Should().ThrowAsync<DomainException>().WithMessage("*ya fue registrado*");
    }

    // ── Corregir ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task CorregirAsync_GastoExistente_ReemplazaLosDatosYGuarda()
    {
        var gasto = UnGastoGuardado(5);
        _gastos.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(gasto);

        var resultado = await _sut.CorregirAsync(IdGerente, 5, Datos());

        gasto.Monto.Should().Be(15000m);
        gasto.Categoria.Should().Be(CategoriaGastoEnum.ServiciosPublicos);
        resultado.IdGasto.Should().Be(5);
        await _gastos.Received(1).UpdateAsync(gasto, Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CorregirAsync_GastoInexistente_LanzaDomainException()
    {
        var act = () => _sut.CorregirAsync(IdGerente, 404, Datos());

        await act.Should().ThrowAsync<DomainException>().WithMessage("*no existe*");
    }

    [Fact]
    public async Task CorregirAsync_ActorQueNoEsGerente_LanzaOperacionNoAutorizada()
    {
        var act = () => _sut.CorregirAsync(IdCajero, 5, Datos());

        await act.Should().ThrowAsync<OperacionNoAutorizadaException>();
    }

    // ── Anular ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AnularAsync_GastoExistente_LoDaDeBajaLogicaYGuarda()
    {
        var gasto = UnGastoGuardado(5);
        _gastos.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(gasto);

        await _sut.AnularAsync(IdGerente, 5);

        gasto.IsDeleted.Should().BeTrue();
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnularAsync_ActorQueNoEsGerente_LanzaOperacionNoAutorizadaYNoToca()
    {
        var act = () => _sut.AnularAsync(IdCajero, 5);

        await act.Should().ThrowAsync<OperacionNoAutorizadaException>();
        await _gastos.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    // ── Listar ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ListarAsync_GerenteConFiltroValido_DelegaEnElPuertoDeConsulta()
    {
        var filtro = new FiltroGastosDto { Desde = new DateOnly(2026, 11, 1), Hasta = new DateOnly(2026, 11, 30) };
        var esperado = new ListadoGastosDto { Filas = [], Total = 0m };
        _consultas.ListarAsync(filtro, Arg.Any<CancellationToken>()).Returns(esperado);

        var resultado = await _sut.ListarAsync(IdGerente, filtro);

        resultado.Should().BeSameAs(esperado);
    }

    [Fact]
    public async Task ListarAsync_DesdePosteriorAHasta_LanzaValidationExceptionSinConsultar()
    {
        var filtro = new FiltroGastosDto { Desde = new DateOnly(2026, 12, 1), Hasta = new DateOnly(2026, 11, 1) };

        var act = () => _sut.ListarAsync(IdGerente, filtro);

        await act.Should().ThrowAsync<ValidationException>();
        await _consultas.DidNotReceiveWithAnyArgs().ListarAsync(default!, default);
    }

    [Fact]
    public async Task ListarAsync_ActorQueNoEsGerente_LanzaOperacionNoAutorizada()
    {
        var filtro = new FiltroGastosDto { Desde = new DateOnly(2026, 11, 1), Hasta = new DateOnly(2026, 11, 30) };

        var act = () => _sut.ListarAsync(IdCajero, filtro);

        await act.Should().ThrowAsync<OperacionNoAutorizadaException>();
    }
}
