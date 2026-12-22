using System.Linq.Expressions;
using FluentAssertions;
using FluentValidation;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Application.Services;
using Retail.Application.Validators.Proveedores;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.Application.UnitTests.Services;

public class EdicionItemCatalogoServiceTests
{
    private readonly ICatalogoProveedorQueryService _catalogo = Substitute.For<ICatalogoProveedorQueryService>();
    private readonly IRepository<Articulo> _articulos = Substitute.For<IRepository<Articulo>>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly EdicionItemCatalogoService _sut;
    private readonly CatalogoProveedor _item = CatalogoProveedor.Crear(1, "COD-001", "Resma A4", 4500m, "779", null, null, null, true);

    public EdicionItemCatalogoServiceTests()
    {
        var configuracion = Substitute.For<IConfiguracionComercialService>();
        configuracion.ObtenerRedondeoPrecioAsync(Arg.Any<CancellationToken>()).Returns(RedondeoPrecioEnum.EnteroMasCercano);
        _item.Id = 40;
        _catalogo.ObtenerPorIdAsync(40, Arg.Any<CancellationToken>()).Returns(_item);
        _articulos.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), false, Arg.Any<CancellationToken>())
            .Returns(new List<Articulo>());

        _sut = new EdicionItemCatalogoService(_catalogo, _articulos, _unitOfWork, new ActualizarItemCatalogoValidator(), configuracion);
    }

    private static ActualizarItemCatalogoDto Dto(decimal costo = 5000m, string descripcion = "Resma A4 80g")
    {
        return new ActualizarItemCatalogoDto { IdCatalogoProveedor = 40, Descripcion = descripcion, CostoReposicion = costo };
    }

    // Devuelve el artículo cuando la consulta lo cumple, así la prueba también verifica el filtro.
    private void ConArticulos(params Articulo[] articulos)
    {
        _articulos.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), false, Arg.Any<CancellationToken>())
            .Returns(llamada => articulos.Where(llamada.Arg<Expression<Func<Articulo, bool>>>().Compile()).ToList());
    }

    [Fact]
    public async Task ActualizarAsync_ConDatosValidos_EditaElItemYGuardaUnaVez()
    {
        await _sut.ActualizarAsync(Dto());

        _item.DescripcionProveedor.Should().Be("Resma A4 80g");
        _item.CostoReposicion.Should().Be(5000m);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarAsync_ItemPrincipalConCostoNuevo_RecalculaArticuloYPresentacion()
    {
        var articulo = new Articulo { Id = 7, CostoReposicion = 4500m, PorcentajeGanancia = 50m, PrecioVenta = 6750m };
        _item.AsignarArticulo(articulo);
        articulo.MarcarFuentePrincipal(_item, RedondeoPrecioEnum.EnteroMasCercano);
        var presentacion = new Articulo { Id = 8, IdArticuloOrigen = 7, UnidadesPorOrigen = 10, CostoReposicion = 450m, PorcentajeGanancia = 100m };
        ConArticulos(articulo, presentacion);

        await _sut.ActualizarAsync(Dto(costo: 5000m));

        articulo.CostoReposicion.Should().Be(5000m);
        articulo.PrecioVenta.Should().Be(7500m);
        presentacion.CostoReposicion.Should().Be(500m);
        await _articulos.Received(1).UpdateAsync(presentacion, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarAsync_ItemInexistente_LanzaDomainException()
    {
        var act = () => _sut.ActualizarAsync(Dto() with { IdCatalogoProveedor = 99 });

        await act.Should().ThrowAsync<DomainException>();
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(0, "Resma")]
    [InlineData(10, "")]
    public async Task ActualizarAsync_ConDatosInvalidos_LanzaValidationExceptionSinLeerElItem(int costo, string descripcion)
    {
        var act = () => _sut.ActualizarAsync(Dto(costo, descripcion));

        await act.Should().ThrowAsync<ValidationException>();
        await _catalogo.DidNotReceive().ObtenerPorIdAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarAsync_SiFallaElGuardado_DescartaLosCambios()
    {
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("sin conexión"));

        var act = () => _sut.ActualizarAsync(Dto());

        await act.Should().ThrowAsync<InvalidOperationException>();
        _unitOfWork.Received(1).DescartarCambios();
    }
}
