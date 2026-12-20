using FluentAssertions;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.Domain.UnitTests.Entities;

public class GastoTests
{
    private const int IdUsuario = 2;

    private static Gasto UnGastoValido() => Gasto.Registrar(
        IdUsuario,
        DateTime.UtcNow.AddDays(-1),
        15000.50m,
        CategoriaGastoEnum.ServiciosPublicos,
        "Luz de noviembre",
        Compra.TipoFactura,
        "0001-00000123",
        idProveedor: 7);

    // ── Registrar ─────────────────────────────────────────────────────────────

    [Fact]
    public void Registrar_DatosValidos_ConservaTodosLosDatos()
    {
        var gasto = UnGastoValido();

        gasto.IdUsuario.Should().Be(IdUsuario);
        gasto.Monto.Should().Be(15000.50m);
        gasto.Categoria.Should().Be(CategoriaGastoEnum.ServiciosPublicos);
        gasto.Descripcion.Should().Be("Luz de noviembre");
        gasto.TipoComprobante.Should().Be(Compra.TipoFactura);
        gasto.NumeroComprobante.Should().Be("0001-00000123");
        gasto.IdProveedor.Should().Be(7);
        gasto.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Registrar_SinProveedor_LoDejaEnNulo()
    {
        var gasto = Gasto.Registrar(
            IdUsuario, DateTime.UtcNow, 800m, CategoriaGastoEnum.Insumos, "Resma", Compra.TipoFactura, "A-1");

        gasto.IdProveedor.Should().BeNull();
    }

    [Fact]
    public void Registrar_TextosConEspacios_LosRecorta()
    {
        var gasto = Gasto.Registrar(
            IdUsuario, DateTime.UtcNow, 800m, CategoriaGastoEnum.Insumos, "  Tinta  ", " REMITO ", "  ");

        gasto.Descripcion.Should().Be("Tinta");
        gasto.TipoComprobante.Should().Be(Compra.TipoRemito);
        gasto.NumeroComprobante.Should().BeEmpty();
    }

    [Fact]
    public void Registrar_MontoConMasDeDosDecimales_LoRedondeaConLaPoliticaMonetaria()
    {
        var gasto = Gasto.Registrar(
            IdUsuario, DateTime.UtcNow, 100.456m, CategoriaGastoEnum.Otros, "Varios", Compra.TipoRemito, null);

        gasto.Monto.Should().Be(100.46m);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Registrar_UsuarioInvalido_LanzaArgumentOutOfRangeException(int idUsuario)
    {
        var act = () => Gasto.Registrar(
            idUsuario, DateTime.UtcNow, 1m, CategoriaGastoEnum.Otros, "x", Compra.TipoRemito, null);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Registrar_MontoNoPositivo_LanzaArgumentOutOfRangeException(double monto)
    {
        var act = () => Gasto.Registrar(
            IdUsuario, DateTime.UtcNow, (decimal)monto, CategoriaGastoEnum.Otros, "x", Compra.TipoRemito, null);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Registrar_CategoriaInexistente_LanzaDomainException()
    {
        var act = () => Gasto.Registrar(
            IdUsuario, DateTime.UtcNow, 1m, (CategoriaGastoEnum)99, "x", Compra.TipoRemito, null);

        act.Should().Throw<DomainException>().WithMessage("*categoría*");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Registrar_DescripcionVacia_LanzaArgumentException(string descripcion)
    {
        var act = () => Gasto.Registrar(
            IdUsuario, DateTime.UtcNow, 1m, CategoriaGastoEnum.Otros, descripcion, Compra.TipoRemito, null);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Registrar_DescripcionDemasiadoLarga_LanzaDomainException()
    {
        var larga = new string('a', Gasto.LongitudMaximaDescripcion + 1);

        var act = () => Gasto.Registrar(
            IdUsuario, DateTime.UtcNow, 1m, CategoriaGastoEnum.Otros, larga, Compra.TipoRemito, null);

        act.Should().Throw<DomainException>().WithMessage("*descripción*");
    }

    [Theory]
    [InlineData("A")]
    [InlineData("factura")]
    [InlineData("TICKET")]
    public void Registrar_TipoComprobanteNoAdmitido_LanzaDomainException(string tipo)
    {
        var act = () => Gasto.Registrar(
            IdUsuario, DateTime.UtcNow, 1m, CategoriaGastoEnum.Otros, "x", tipo, "1");

        act.Should().Throw<DomainException>().WithMessage("*FACTURA o REMITO*");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Registrar_FacturaSinNumero_LanzaDomainException(string? numero)
    {
        var act = () => Gasto.Registrar(
            IdUsuario, DateTime.UtcNow, 1m, CategoriaGastoEnum.Otros, "x", Compra.TipoFactura, numero);

        act.Should().Throw<DomainException>().WithMessage("*número*");
    }

    [Fact]
    public void Registrar_RemitoSinNumero_Admitido()
    {
        var gasto = Gasto.Registrar(
            IdUsuario, DateTime.UtcNow, 1m, CategoriaGastoEnum.Otros, "x", Compra.TipoRemito, null);

        gasto.NumeroComprobante.Should().BeEmpty();
    }

    [Fact]
    public void Registrar_FechaFutura_LanzaDomainException()
    {
        var act = () => Gasto.Registrar(
            IdUsuario, DateTime.UtcNow.AddDays(10), 1m, CategoriaGastoEnum.Otros, "x", Compra.TipoRemito, null);

        act.Should().Throw<DomainException>().WithMessage("*futura*");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Registrar_ProveedorInvalido_LanzaArgumentOutOfRangeException(int idProveedor)
    {
        var act = () => Gasto.Registrar(
            IdUsuario, DateTime.UtcNow, 1m, CategoriaGastoEnum.Otros, "x", Compra.TipoRemito, null, idProveedor);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    // ── Corregir ──────────────────────────────────────────────────────────────

    [Fact]
    public void Corregir_DatosValidos_ReemplazaLosDatosYConservaAlUsuario()
    {
        var gasto = UnGastoValido();

        gasto.Corregir(
            DateTime.UtcNow, 20000m, CategoriaGastoEnum.Alquiler, "Alquiler diciembre", Compra.TipoRemito, null);

        gasto.Monto.Should().Be(20000m);
        gasto.Categoria.Should().Be(CategoriaGastoEnum.Alquiler);
        gasto.Descripcion.Should().Be("Alquiler diciembre");
        gasto.TipoComprobante.Should().Be(Compra.TipoRemito);
        gasto.NumeroComprobante.Should().BeEmpty();
        gasto.IdProveedor.Should().BeNull();
        gasto.IdUsuario.Should().Be(IdUsuario);
    }

    [Fact]
    public void Corregir_DatosInvalidos_NoModificaElGasto()
    {
        var gasto = UnGastoValido();

        var act = () => gasto.Corregir(
            DateTime.UtcNow, 20000m, CategoriaGastoEnum.Alquiler, "Otro", Compra.TipoFactura, null);

        act.Should().Throw<DomainException>();
        gasto.Monto.Should().Be(15000.50m);
        gasto.Descripcion.Should().Be("Luz de noviembre");
        gasto.NumeroComprobante.Should().Be("0001-00000123");
    }

    // ── Baja lógica ───────────────────────────────────────────────────────────

    [Fact]
    public void MarkAsDeleted_GastoVigente_LoDaDeBaja()
    {
        var gasto = UnGastoValido();

        gasto.MarkAsDeleted();

        gasto.IsDeleted.Should().BeTrue();
    }
}
