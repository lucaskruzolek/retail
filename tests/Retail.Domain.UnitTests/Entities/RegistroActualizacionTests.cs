using FluentAssertions;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;
using Xunit;

namespace Retail.Domain.UnitTests.Entities;

public class RegistroActualizacionTests
{
    private static readonly DateTime Ahora = new(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);
    private static readonly VersionProducto V130 = VersionProducto.Parse("1.3.0");

    private static RegistroActualizacion Aprobada() =>
        RegistroActualizacion.Aprobar(V130, Ahora.AddHours(8), 7, "gerente", Ahora);

    // ───────────────────── Fábricas ─────────────────────

    [Fact]
    public void Aprobar_DatosValidos_QuedaAprobadaConLaFotoDelUsuario()
    {
        var registro = RegistroActualizacion.Aprobar(V130, Ahora.AddHours(8), 7, "  gerente ", Ahora);

        registro.Version.Should().Be("1.3.0");
        registro.Estado.Should().Be(EstadoActualizacionEnum.Aprobada);
        registro.FechaProgramadaUtc.Should().Be(Ahora.AddHours(8));
        registro.IdUsuarioAprobo.Should().Be(7);
        registro.NombreUsuarioAprobo.Should().Be("gerente");
        registro.FechaAprobacionUtc.Should().Be(Ahora);
        registro.FechaFinUtc.Should().BeNull();
        registro.ObtenerVersion().Should().Be(V130);
    }

    [Fact]
    public void Aprobar_FechaAnteriorAUnMinutoAtras_LanzaDomainException()
    {
        var accion = () => RegistroActualizacion.Aprobar(V130, Ahora.AddMinutes(-2), 7, "gerente", Ahora);

        accion.Should().Throw<DomainException>();
    }

    [Fact]
    public void Aprobar_FechaDentroDelMinutoDeTolerancia_Acepta()
    {
        var registro = RegistroActualizacion.Aprobar(V130, Ahora.AddSeconds(-30), 7, "gerente", Ahora);

        registro.Estado.Should().Be(EstadoActualizacionEnum.Aprobada);
    }

    [Theory]
    [InlineData(0, "gerente")]
    [InlineData(-1, "gerente")]
    [InlineData(7, "")]
    [InlineData(7, "   ")]
    public void Aprobar_UsuarioIncompleto_LanzaDomainException(int idUsuario, string nombre)
    {
        var accion = () => RegistroActualizacion.Aprobar(V130, Ahora, idUsuario, nombre, Ahora);

        accion.Should().Throw<DomainException>();
    }

    [Fact]
    public void Aprobar_NombreMuyLargo_LanzaDomainException()
    {
        var accion = () => RegistroActualizacion.Aprobar(V130, Ahora, 7, new string('x', 101), Ahora);

        accion.Should().Throw<DomainException>();
    }

    [Fact]
    public void AprobarAutomaticamente_CanalPiloto_NoTieneUsuarioYEstaLista()
    {
        var registro = RegistroActualizacion.AprobarAutomaticamente(V130, Ahora);

        registro.IdUsuarioAprobo.Should().BeNull();
        registro.NombreUsuarioAprobo.Should().Be(RegistroActualizacion.NombreSistema);
        registro.EstaListaParaAplicar(Ahora).Should().BeTrue();
    }

    [Fact]
    public void MotivoMantenimientoPara_Version_UsaElTextoDelContrato()
    {
        RegistroActualizacion.MotivoMantenimientoPara(V130).Should().Be("Actualización a la versión 1.3.0");
    }

    // ───────────────────── EstaListaParaAplicar ─────────────────────

    [Fact]
    public void EstaListaParaAplicar_FechaFutura_EsFalso()
    {
        Aprobada().EstaListaParaAplicar(Ahora).Should().BeFalse();
    }

    [Fact]
    public void EstaListaParaAplicar_LlegoLaHora_EsVerdadero()
    {
        Aprobada().EstaListaParaAplicar(Ahora.AddHours(8)).Should().BeTrue();
    }

    [Fact]
    public void EstaListaParaAplicar_YaNoEstaAprobada_EsFalso()
    {
        var registro = Aprobada();
        registro.Cancelar(Ahora);

        registro.EstaListaParaAplicar(Ahora.AddDays(1)).Should().BeFalse();
    }

    // ───────────────────── Transiciones ─────────────────────

    [Fact]
    public void RegistrarAplicada_DesdeAprobada_GuardaLaVersionAnteriorYLaFechaFin()
    {
        var registro = Aprobada();

        registro.RegistrarAplicada(VersionProducto.Parse("1.2.0"), Ahora.AddHours(9));

        registro.Estado.Should().Be(EstadoActualizacionEnum.Aplicada);
        registro.VersionAnterior.Should().Be("1.2.0");
        registro.FechaFinUtc.Should().Be(Ahora.AddHours(9));
    }

    [Fact]
    public void RegistrarFallo_DesdeAprobada_GuardaElDetalle()
    {
        var registro = Aprobada();

        registro.RegistrarFallo("  la migración falló ", Ahora);

        registro.Estado.Should().Be(EstadoActualizacionEnum.Fallida);
        registro.Detalle.Should().Be("la migración falló");
        registro.FechaFinUtc.Should().Be(Ahora);
    }

    [Fact]
    public void RegistrarFallo_DetalleVacio_GuardaUnTextoGenerico()
    {
        var registro = Aprobada();

        registro.RegistrarFallo("  ", Ahora);

        registro.Detalle.Should().Be("Error sin detalle.");
    }

    [Fact]
    public void RegistrarFallo_DetalleMuyLargo_SeTrunca()
    {
        var registro = Aprobada();

        registro.RegistrarFallo(new string('e', 5000), Ahora);

        registro.Detalle.Should().HaveLength(RegistroActualizacion.LongitudMaximaDetalle);
    }

    [Fact]
    public void Cancelar_DesdeAprobada_QuedaCancelada()
    {
        var registro = Aprobada();

        registro.Cancelar(Ahora);

        registro.Estado.Should().Be(EstadoActualizacionEnum.Cancelada);
        registro.FechaFinUtc.Should().Be(Ahora);
    }

    [Fact]
    public void Transiciones_DesdeUnEstadoFinal_LanzanTransicionInvalida()
    {
        var registro = Aprobada();
        registro.Cancelar(Ahora);

        var aplicar = () => registro.RegistrarAplicada(null, Ahora);
        var fallar = () => registro.RegistrarFallo("x", Ahora);
        var cancelar = () => registro.Cancelar(Ahora);

        aplicar.Should().Throw<TransicionActualizacionInvalidaException>()
            .Which.EstadoActual.Should().Be(EstadoActualizacionEnum.Cancelada);
        fallar.Should().Throw<TransicionActualizacionInvalidaException>();
        cancelar.Should().Throw<TransicionActualizacionInvalidaException>();
    }

    [Theory]
    [InlineData("Actualización a la versión 1.3.0", true)]
    [InlineData("Aplicando la actualización a la versión 1.3.0", true)]
    [InlineData("Aplicando la actualización a la versión 1.3.0 · 42 % · Descargando", true)]
    [InlineData("Aplicando la actualización a la versión 1.3.01", false)]
    [InlineData("Restauración de la base de datos", false)]
    [InlineData(null, false)]
    public void EsMotivoDe_SegunElAviso_ReconoceTodosLosPasosDeEsaVersion(string? motivo, bool esperado)
    {
        RegistroActualizacion.EsMotivoDe(VersionProducto.Parse("1.3.0"), motivo).Should().Be(esperado);
    }

    [Theory]
    [InlineData("Aplicando la actualización a la versión 1.3.0 · 42 % · Descargando", "42 % · Descargando")]
    [InlineData("Aplicando la actualización a la versión 1.3.0", null)]
    [InlineData("Actualización a la versión 1.3.0", null)]
    [InlineData(null, null)]
    public void ObtenerProgreso_SoloConElServidorTrabajando_DevuelveElAvance(string? motivo, string? esperado)
    {
        RegistroActualizacion.ObtenerProgreso(motivo).Should().Be(esperado);
    }
}
