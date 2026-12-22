using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Retail.Application.DTOs.Listas;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;
using Retail.Infrastructure.IntegrationTests.TestData;
using Retail.Infrastructure.Persistence.Services;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests;

/// <summary>
/// Descuentos (RF-38) contra SQL Server: persistencia, restricciones CHECK y paridad entre el total de las listas
/// calculado en SQL y el del Dominio.
/// </summary>
public class DescuentosPersistenciaTests : ListasPruebaBase
{
    public DescuentosPersistenciaTests()
        : base("Descuentos")
    {
    }

    private static DescuentoComercial Porcentaje(decimal valor)
    {
        return DescuentoComercial.Crear(TipoDescuentoEnum.Porcentaje, valor);
    }

    private static DescuentoComercial Monto(decimal valor)
    {
        return DescuentoComercial.Crear(TipoDescuentoEnum.Monto, valor);
    }

    [Fact]
    public async Task Venta_ConDescuentos_SePersisteYSeRecuperaConTipoValorEImporte()
    {
        var idTurno = await SembrarTurnoAsync();
        var articulo = await SembrarArticuloAsync("Cuaderno", 1235m);
        var venta = Venta.Registrar(idTurno, IdUsuario, null);
        venta.AgregarItem(articulo.Id, 1, 1235m, 500m, TratamientoIvaEnum.Gravado21, Porcentaje(10m));
        venta.AplicarDescuento(Monto(11m));
        venta.ImputarPago(MedioPagoEnum.Efectivo, venta.Total);
        Contexto.Ventas.Add(venta);
        await Contexto.SaveChangesAsync();
        Contexto.ChangeTracker.Clear();

        var leida = await Contexto.Ventas.Include(v => v.Detalles).SingleAsync(v => v.Id == venta.Id);

        leida.DescuentoItems.Should().Be(124m);
        leida.DescuentoComercial.Should().Be(Monto(11m));
        leida.Descuento.Should().Be(11m);
        leida.Total.Should().Be(1100m);
        var linea = leida.Detalles.Single();
        linea.DescuentoComercial.Should().Be(Porcentaje(10m));
        linea.MontoDescuento.Should().Be(124m);
        linea.SubtotalItem.Should().Be(1111m);
    }

    [Theory]
    [InlineData("'Monto'", "NULL")]
    [InlineData("NULL", "10")]
    [InlineData("'Monto'", "0")]
    [InlineData("'Porcentaje'", "100.01")]
    [InlineData("'Otro'", "10")]
    public async Task Check_TipoYValorInconsistentes_SonRechazados(string tipo, string valor)
    {
        var articulo = await SembrarArticuloAsync("Cuaderno", 1000m);
        var lista = await SembrarListaAsync("Útiles", (articulo, 1));

#pragma warning disable EF1002 // Valores fijos de la propia prueba
        var enLista = () => Contexto.Database.ExecuteSqlRawAsync(
            $"UPDATE LISTAS_ARTICULOS SET tipo_descuento = {tipo}, valor_descuento = {valor} WHERE id_lista = {lista.Id}");
        var enRenglon = () => Contexto.Database.ExecuteSqlRawAsync(
            $"UPDATE RENGLONES_LISTA SET tipo_descuento = {tipo}, valor_descuento = {valor} WHERE id_lista = {lista.Id}");
#pragma warning restore EF1002

        await enLista.Should().ThrowAsync<SqlException>().WithMessage("*CK_LISTAS_ARTICULOS_Descuento*");
        await enRenglon.Should().ThrowAsync<SqlException>().WithMessage("*CK_RENGLONES_LISTA_Descuento*");
    }

    [Fact]
    public async Task ListarAsync_ConDescuentos_ElTotalEnSqlCoincideConElDelDominio()
    {
        // Arrange: 10 % de 1235 = 123,5 => 124 y 10 % de 1245 = 124,5 => 125 (medio peso, lejos del cero).
        var a = await SembrarArticuloAsync("Cuaderno", 1235m);
        var b = await SembrarArticuloAsync("Carpeta", 1245m);
        var c = await SembrarArticuloAsync("Lápiz", 100m);
        var d = await SembrarArticuloAsync("Goma", 999.99m);
        var lista = ListaArticulos.Crear(
            "Útiles",
            IdUsuario,
            [
                new RenglonAListar(a.Id, 1, Porcentaje(10m)),
                new RenglonAListar(b.Id, 1, Porcentaje(10m)),
                new RenglonAListar(c.Id, 2, Monto(500m)),
                new RenglonAListar(d.Id, 1, Porcentaje(100m))
            ],
            Porcentaje(10m));
        Contexto.Listas.Add(lista);
        await Contexto.SaveChangesAsync();

        var servicio = new ListaQueryService(NuevoContexto());

        // Act
        var resumen = (await servicio.ListarAsync(new ConsultaListasDto())).Items.Single();
        var detalle = await servicio.ObtenerAsync(lista.Id);

        // Assert: 1111 + 1120 + 0 + 0 = 2231, menos 10 % (223) = 2008
        resumen.TotalEstimado.Should().Be(2008m);
        detalle!.TotalEstimado.Should().Be(2008m);
        detalle.MontoDescuento.Should().Be(223m);
        detalle.Renglones.Sum(r => r.MontoDescuento).Should().Be(124m + 125m + 200m + 999.99m);
    }
}
