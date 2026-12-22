using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.App.ViewModels.Proveedores;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

public class EditarItemCatalogoViewModelTests
{
    private readonly IEdicionItemCatalogoService _edicion = Substitute.For<IEdicionItemCatalogoService>();
    private readonly IProveedorService _proveedores = Substitute.For<IProveedorService>();
    private readonly IMarcaService _marcas = Substitute.For<IMarcaService>();
    private readonly EditarItemCatalogoViewModel _sut;

    public EditarItemCatalogoViewModelTests()
    {
        _marcas.ListarAsync(null).ReturnsForAnyArgs([]);
        _proveedores.ListarValoresDeClasificacionAsync(default).ReturnsForAnyArgs([]);
        _sut = new EditarItemCatalogoViewModel(_edicion, _proveedores, _marcas, NullLogger<EditarItemCatalogoViewModel>.Instance);
    }

    private static CatalogoProveedorDto Item(bool esCargaManual = false, bool vinculado = false)
    {
        return new CatalogoProveedorDto
        {
            Id = 40,
            IdProveedor = 1,
            CodigoProveedor = "COD-001",
            DescripcionProveedor = "Resma A4",
            CostoReposicion = 4500m,
            CodigoBarras = "779",
            MarcaProveedor = "Ledesma",
            EsCargaManual = esCargaManual,
            EstaVinculado = vinculado,
            NombreArticuloTienda = vinculado ? "Resma tienda" : null
        };
    }

    [Fact]
    public async Task InicializarAsync_ConItem_CargaSusDatos()
    {
        await _sut.InicializarAsync(Item());

        _sut.Codigo.Should().Be("COD-001");
        _sut.Descripcion.Should().Be("Resma A4");
        _sut.Costo.Should().Be(4500m);
        _sut.CodigoBarras.Should().Be("779");
        _sut.Marca.Should().Be("Ledesma");
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, false, true)]
    [InlineData(true, true, true)]
    public async Task InicializarAsync_SegunElItem_AvisaLasConsecuencias(bool manual, bool vinculado, bool hayAviso)
    {
        await _sut.InicializarAsync(Item(manual, vinculado));

        _sut.TieneAviso.Should().Be(hayAviso);
    }

    [Fact]
    public async Task GuardarCommand_ConDatosValidos_ActualizaElItem()
    {
        await _sut.InicializarAsync(Item());
        _sut.CodigoBarras = "  ";
        _sut.Costo = 5000m;

        await _sut.GuardarCommand.ExecuteAsync(null);

        _sut.DialogResult.Should().BeTrue();
        await _edicion.Received(1).ActualizarAsync(
            Arg.Is<ActualizarItemCatalogoDto>(d => d.IdCatalogoProveedor == 40 && d.CostoReposicion == 5000m && d.CodigoBarras == null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GuardarCommand_ConReglaDeNegocioRechazada_MuestraElErrorYNoCierra()
    {
        _edicion.ActualizarAsync(default!).ThrowsAsyncForAnyArgs(new DomainException("No se encontró el ítem."));
        await _sut.InicializarAsync(Item());

        await _sut.GuardarCommand.ExecuteAsync(null);

        _sut.DialogResult.Should().BeFalse();
        _sut.MensajeError.Should().Be("No se encontró el ítem.");
    }
}
