using FluentAssertions;
using Retail.Domain.Enums;
using Xunit;

namespace Retail.Domain.UnitTests.Enums;

public class EnumsTests
{
    [Fact]
    public void RolUsuarioEnum_DebeContenerLosCuatroRolesDefinidos()
    {
        // Los valores son los identificadores de la tabla de roles: renumerarlos cambiaría el rol de los usuarios guardados.
        ((int)RolUsuarioEnum.Cajero).Should().Be(1);
        ((int)RolUsuarioEnum.Encargado).Should().Be(2);
        ((int)RolUsuarioEnum.Gerente).Should().Be(3);
        ((int)RolUsuarioEnum.Administrador).Should().Be(4);
        Enum.GetValues<RolUsuarioEnum>().Should().HaveCount(4);
    }

    [Fact]
    public void TipoBackupEnum_DebeContenerLosCuatroOrigenes()
    {
        ((int)TipoBackupEnum.Manual).Should().Be(1);
        ((int)TipoBackupEnum.Automatico).Should().Be(2);
        ((int)TipoBackupEnum.PreRestauracion).Should().Be(3);
        ((int)TipoBackupEnum.PreMigracion).Should().Be(4);
        Enum.GetValues<TipoBackupEnum>().Should().HaveCount(4);
    }

    [Fact]
    public void OrigenRestauracionEnum_DebeContenerLaAplicacionYLaConsola()
    {
        ((int)OrigenRestauracionEnum.Aplicacion).Should().Be(1);
        ((int)OrigenRestauracionEnum.Consola).Should().Be(2);
        Enum.GetValues<OrigenRestauracionEnum>().Should().HaveCount(2);
    }

    [Fact]
    public void OrigenClasificacionEnum_DebeContenerLosTresOrigenes()
    {
        // Se persisten: renumerarlos cambiaría el origen de los artículos guardados.
        ((int)OrigenClasificacionEnum.Manual).Should().Be(1);
        ((int)OrigenClasificacionEnum.SugerenciaAceptada).Should().Be(2);
        ((int)OrigenClasificacionEnum.SugerenciaCorregida).Should().Be(3);
        Enum.GetValues<OrigenClasificacionEnum>().Should().HaveCount(3);
    }

    [Fact]
    public void TipoEquivalenciaEnum_DebeContenerCategoriaYMarca()
    {
        ((int)TipoEquivalenciaEnum.Categoria).Should().Be(1);
        ((int)TipoEquivalenciaEnum.Marca).Should().Be(2);
        Enum.GetValues<TipoEquivalenciaEnum>().Should().HaveCount(2);
    }

    [Fact]
    public void EstadoBackupEnum_DebeContenerElCicloDeVidaCompleto()
    {
        ((int)EstadoBackupEnum.EnCurso).Should().Be(1);
        ((int)EstadoBackupEnum.Exitoso).Should().Be(2);
        ((int)EstadoBackupEnum.Verificado).Should().Be(3);
        ((int)EstadoBackupEnum.Fallido).Should().Be(4);
        ((int)EstadoBackupEnum.ArchivoPurgado).Should().Be(5);
        Enum.GetValues<EstadoBackupEnum>().Should().HaveCount(5);
    }

    [Fact]
    public void MedioPagoEnum_DebeSoportarCincoMediosDePago()
    {
        ((int)MedioPagoEnum.Efectivo).Should().Be(1);
        ((int)MedioPagoEnum.TarjetaDebito).Should().Be(2);
        ((int)MedioPagoEnum.TarjetaCredito).Should().Be(3);
        ((int)MedioPagoEnum.TransferenciaQr).Should().Be(4);
        ((int)MedioPagoEnum.CuentaCorriente).Should().Be(5);
    }

    [Fact]
    public void EstadoComprobanteFiscalEnum_DebeContenerLosCuatroEstadosDelCicloDeVida()
    {
        ((int)EstadoComprobanteFiscalEnum.PendienteDeEmision).Should().Be(1);
        ((int)EstadoComprobanteFiscalEnum.Incierto).Should().Be(2);
        ((int)EstadoComprobanteFiscalEnum.Autorizado).Should().Be(3);
        ((int)EstadoComprobanteFiscalEnum.Rechazado).Should().Be(4);
        Enum.GetValues<EstadoComprobanteFiscalEnum>().Should().HaveCount(4);
    }

    [Fact]
    public void TipoComprobanteFiscalEnum_DebeContenerFacturasAByC()
    {
        ((int)TipoComprobanteFiscalEnum.FacturaA).Should().Be(1);
        ((int)TipoComprobanteFiscalEnum.FacturaB).Should().Be(2);
        ((int)TipoComprobanteFiscalEnum.FacturaC).Should().Be(3);
        Enum.GetValues<TipoComprobanteFiscalEnum>().Should().HaveCount(3);
    }

    [Fact]
    public void TratamientoIvaEnum_DebeContenerGravado21Gravado10_5YExento()
    {
        ((int)TratamientoIvaEnum.Gravado21).Should().Be(1);
        ((int)TratamientoIvaEnum.Gravado10_5).Should().Be(2);
        ((int)TratamientoIvaEnum.Exento).Should().Be(3);
    }

    [Fact]
    public void CondicionIvaEnum_DebeContenerCategoriasFiscalesPrincipales()
    {
        ((int)CondicionIvaEnum.ConsumidorFinal).Should().Be(1);
        ((int)CondicionIvaEnum.ResponsableInscripto).Should().Be(2);
        ((int)CondicionIvaEnum.Monotributo).Should().Be(3);
        ((int)CondicionIvaEnum.Exento).Should().Be(4);
    }

    [Fact]
    public void FiltroStockArticuloEnum_DebeContenerLosCuatroEstadosDisjuntosDeInventario()
    {
        // Sin valor "Todos": no marcar ningún estado es no filtrar
        ((int)FiltroStockArticuloEnum.SinStock).Should().Be(1);
        ((int)FiltroStockArticuloEnum.StockBajo).Should().Be(2);
        ((int)FiltroStockArticuloEnum.ConStock).Should().Be(3);
        ((int)FiltroStockArticuloEnum.SinAviso).Should().Be(4);
        Enum.GetValues<FiltroStockArticuloEnum>().Should().HaveCount(4);
    }
}
