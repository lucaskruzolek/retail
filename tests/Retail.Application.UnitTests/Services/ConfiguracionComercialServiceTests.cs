using System.Linq.Expressions;
using FluentAssertions;
using FluentValidation;
using NSubstitute;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Services;
using Retail.Application.Validators.Fiscal;
using Retail.Application.Validators.Monotributo;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;
using Xunit;

namespace Retail.Application.UnitTests.Services;

/// <summary>
/// Parámetros comerciales globales: política de redondeo del precio de venta (D-38) y datos fiscales del comercio
/// (FE-02, FE-03, FE-04, FE-20). Lectura para todos, cambio solo del Gerente.
/// </summary>
public class ConfiguracionComercialServiceTests
{
    private const int IdGerente = 1;
    private const int IdEncargado = 2;

    private readonly IRepository<ConfiguracionComercial> _configuraciones = Substitute.For<IRepository<ConfiguracionComercial>>();
    private readonly IRepository<Usuario> _usuarios = Substitute.For<IRepository<Usuario>>();
    private readonly IRepository<ComprobanteFiscal> _comprobantes = Substitute.For<IRepository<ComprobanteFiscal>>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly ConfiguracionComercialService _sut;

    public ConfiguracionComercialServiceTests()
    {
        RegistrarUsuario(IdGerente, "gerente", RolUsuarioEnum.Gerente);
        RegistrarUsuario(IdEncargado, "encargado", RolUsuarioEnum.Encargado);
        _sut = new ConfiguracionComercialService(
            _configuraciones,
            _usuarios,
            _comprobantes,
            _unitOfWork,
            new CambiarDatosFiscalesValidator(TimeProvider.System),
            new PerfilMonotributoDtoValidator(),
            TimeProvider.System);
    }

    private void RegistrarUsuario(int id, string nombreUsuario, RolUsuarioEnum rol)
    {
        var email = rol == RolUsuarioEnum.Gerente ? $"{nombreUsuario}@libreria.com" : null;
        var usuario = Usuario.Crear(nombreUsuario, "Juan", "Pérez", "hash", rol, email);
        usuario.Id = id;
        _usuarios.GetByIdAsync(id, false, Arg.Any<CancellationToken>()).Returns(usuario);
    }

    private ConfiguracionComercial RegistrarConfiguracion(RedondeoPrecioEnum redondeo)
    {
        var configuracion = new ConfiguracionComercial { Id = ConfiguracionComercial.IdUnico };
        configuracion.CambiarRedondeoPrecio(redondeo);
        _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, Arg.Any<CancellationToken>()).Returns(configuracion);
        return configuracion;
    }

    [Fact]
    public async Task ObtenerRedondeoPrecioAsync_ConConfiguracion_DevuelveLaPoliticaGuardada()
    {
        RegistrarConfiguracion(RedondeoPrecioEnum.MultiploDe10Superior);

        var redondeo = await _sut.ObtenerRedondeoPrecioAsync();

        redondeo.Should().Be(RedondeoPrecioEnum.MultiploDe10Superior);
    }

    [Fact]
    public async Task ObtenerRedondeoPrecioAsync_SinFilaDeConfiguracion_DevuelveEnteroMasCercano()
    {
        var redondeo = await _sut.ObtenerRedondeoPrecioAsync();

        redondeo.Should().Be(RedondeoPrecioEnum.EnteroMasCercano);
    }

    [Fact]
    public async Task CambiarRedondeoPrecioAsync_PorUnGerente_CambiaLaPoliticaYGuarda()
    {
        var configuracion = RegistrarConfiguracion(RedondeoPrecioEnum.EnteroMasCercano);

        await _sut.CambiarRedondeoPrecioAsync(IdGerente, RedondeoPrecioEnum.MultiploDe100Inferior);

        configuracion.RedondeoPrecio.Should().Be(RedondeoPrecioEnum.MultiploDe100Inferior);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarRedondeoPrecioAsync_PorUnEncargado_LanzaOperacionNoAutorizadaSinGuardar()
    {
        var configuracion = RegistrarConfiguracion(RedondeoPrecioEnum.EnteroMasCercano);

        var accion = () => _sut.CambiarRedondeoPrecioAsync(IdEncargado, RedondeoPrecioEnum.MultiploDe5Superior);

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
        configuracion.RedondeoPrecio.Should().Be(RedondeoPrecioEnum.EnteroMasCercano);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarRedondeoPrecioAsync_ActorInexistente_LanzaOperacionNoAutorizada()
    {
        var accion = () => _sut.CambiarRedondeoPrecioAsync(99, RedondeoPrecioEnum.MultiploDe5Superior);

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
    }

    [Fact]
    public async Task CambiarRedondeoPrecioAsync_SinFilaDeConfiguracion_LaCreaConElIdUnico()
    {
        await _sut.CambiarRedondeoPrecioAsync(IdGerente, RedondeoPrecioEnum.MultiploDe5Inferior);

        await _configuraciones.Received(1).AddAsync(
            Arg.Is<ConfiguracionComercial>(c => c.Id == ConfiguracionComercial.IdUnico
                && c.RedondeoPrecio == RedondeoPrecioEnum.MultiploDe5Inferior),
            Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // ---------- Markup predeterminado (solo precios se redondean, D-38) ----------

    [Fact]
    public async Task ObtenerPorcentajeGananciaPredeterminadoAsync_ConConfiguracion_DevuelveElValorGuardadoSinRedondear()
    {
        var configuracion = RegistrarConfiguracion(RedondeoPrecioEnum.MultiploDe100Superior);
        configuracion.CambiarPorcentajeGananciaPredeterminado(32.55m);

        var porcentaje = await _sut.ObtenerPorcentajeGananciaPredeterminadoAsync();

        porcentaje.Should().Be(32.55m);
    }

    [Fact]
    public async Task ObtenerPorcentajeGananciaPredeterminadoAsync_SinFilaDeConfiguracion_DevuelveElValorDeFabrica()
    {
        var porcentaje = await _sut.ObtenerPorcentajeGananciaPredeterminadoAsync();

        porcentaje.Should().Be(ConfiguracionComercial.PorcentajeGananciaPredeterminadoDeFabrica);
    }

    [Fact]
    public async Task CambiarPorcentajeGananciaPredeterminadoAsync_PorUnGerente_LoCambiaYGuarda()
    {
        var configuracion = RegistrarConfiguracion(RedondeoPrecioEnum.EnteroMasCercano);

        await _sut.CambiarPorcentajeGananciaPredeterminadoAsync(IdGerente, 35m);

        configuracion.PorcentajeGananciaPredeterminado.Should().Be(35m);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarPorcentajeGananciaPredeterminadoAsync_PorUnEncargado_LanzaOperacionNoAutorizadaSinGuardar()
    {
        var configuracion = RegistrarConfiguracion(RedondeoPrecioEnum.EnteroMasCercano);

        var accion = () => _sut.CambiarPorcentajeGananciaPredeterminadoAsync(IdEncargado, 35m);

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
        configuracion.PorcentajeGananciaPredeterminado.Should().Be(40m);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarPorcentajeGananciaPredeterminadoAsync_ValorInvalido_LanzaDomainExceptionSinGuardar()
    {
        RegistrarConfiguracion(RedondeoPrecioEnum.EnteroMasCercano);

        var accion = () => _sut.CambiarPorcentajeGananciaPredeterminadoAsync(IdGerente, -1m);

        await accion.Should().ThrowAsync<DomainException>();
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarPorcentajeGananciaPredeterminadoAsync_SinFilaDeConfiguracion_LaCreaConElIdUnico()
    {
        await _sut.CambiarPorcentajeGananciaPredeterminadoAsync(IdGerente, 30m);

        await _configuraciones.Received(1).AddAsync(
            Arg.Is<ConfiguracionComercial>(c => c.Id == ConfiguracionComercial.IdUnico
                && c.PorcentajeGananciaPredeterminado == 30m),
            Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // ---------- Datos fiscales (FE-02, FE-03, FE-04, FE-20) ----------

    private const string CuitValido = "20123456786";
    private const string OtroCuitValido = "30500010912";

    private ConfiguracionComercial RegistrarConfiguracionFiscal(
        CondicionFiscalEmisorEnum condicion,
        string? cuit,
        decimal tope = 5_000_000m)
    {
        var configuracion = new ConfiguracionComercial { Id = ConfiguracionComercial.IdUnico };
        if (cuit is not null)
        {
            configuracion.CambiarDatosFiscales(condicion, cuit);
        }

        configuracion.CambiarTopeConsumidorFinalAnonimo(tope);
        _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, Arg.Any<CancellationToken>()).Returns(configuracion);
        return configuracion;
    }

    private void RegistrarComprobantesSinAutorizar(int cantidad)
    {
        var comprobantes = Enumerable.Range(1, cantidad)
            .Select(i => ComprobanteFiscal.Crear(i, TipoComprobanteFiscalEnum.FacturaB, 1, ReceptorFiscal.ConsumidorFinalAnonimo(), 100m))
            .ToList();
        _comprobantes.FindAsync(Arg.Any<Expression<Func<ComprobanteFiscal, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(comprobantes);
    }

    private static CambiarDatosFiscalesDto DatosFiscales(
        CondicionFiscalEmisorEnum condicion = CondicionFiscalEmisorEnum.ResponsableInscripto,
        string cuit = CuitValido,
        decimal tope = 5_000_000m)
    {
        return new CambiarDatosFiscalesDto
        {
            CondicionFiscalEmisor = condicion,
            CuitEmisor = cuit,
            TopeConsumidorFinalAnonimo = tope
        };
    }

    [Fact]
    public async Task ObtenerDatosFiscalesAsync_SinFilaDeConfiguracion_DevuelveLosValoresPorDefectoSinFacturacion()
    {
        var datos = await _sut.ObtenerDatosFiscalesAsync();

        datos.CuitEmisor.Should().BeNull();
        datos.FacturacionActiva.Should().BeFalse();
        datos.CondicionFiscalEmisor.Should().Be(CondicionFiscalEmisorEnum.ResponsableInscripto);
        datos.TopeConsumidorFinalAnonimo.Should().Be(ConfiguracionComercial.TopeConsumidorFinalAnonimoPorDefecto);
    }

    [Fact]
    public async Task ObtenerDatosFiscalesAsync_ConCuitCargado_DevuelveLosDatosYFacturacionActiva()
    {
        RegistrarConfiguracionFiscal(CondicionFiscalEmisorEnum.Monotributo, CuitValido, tope: 7_000_000m);

        var datos = await _sut.ObtenerDatosFiscalesAsync();

        datos.CondicionFiscalEmisor.Should().Be(CondicionFiscalEmisorEnum.Monotributo);
        datos.CuitEmisor.Should().Be(CuitValido);
        datos.TopeConsumidorFinalAnonimo.Should().Be(7_000_000m);
        datos.FacturacionActiva.Should().BeTrue();
    }

    [Fact]
    public async Task CambiarDatosFiscalesAsync_PorUnGerenteSinComprobantesPendientes_CambiaLosTresDatosYGuarda()
    {
        var configuracion = RegistrarConfiguracionFiscal(CondicionFiscalEmisorEnum.ResponsableInscripto, null);
        RegistrarComprobantesSinAutorizar(0);

        await _sut.CambiarDatosFiscalesAsync(
            IdGerente,
            DatosFiscales(CondicionFiscalEmisorEnum.Monotributo, "20-12345678-6", tope: 8_000_000m));

        configuracion.CondicionFiscalEmisor.Should().Be(CondicionFiscalEmisorEnum.Monotributo);
        configuracion.CuitEmisor.Should().Be(CuitValido);
        configuracion.TopeConsumidorFinalAnonimo.Should().Be(8_000_000m);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarDatosFiscalesAsync_SinFilaDeConfiguracion_LaCreaConElIdUnico()
    {
        RegistrarComprobantesSinAutorizar(0);

        await _sut.CambiarDatosFiscalesAsync(IdGerente, DatosFiscales());

        await _configuraciones.Received(1).AddAsync(
            Arg.Is<ConfiguracionComercial>(c => c.Id == ConfiguracionComercial.IdUnico && c.CuitEmisor == CuitValido),
            Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarDatosFiscalesAsync_CambiaLaCondicionConComprobantesSinAutorizar_LanzaDomainExceptionSinGuardar()
    {
        var configuracion = RegistrarConfiguracionFiscal(CondicionFiscalEmisorEnum.ResponsableInscripto, CuitValido);
        RegistrarComprobantesSinAutorizar(1);

        var accion = () => _sut.CambiarDatosFiscalesAsync(IdGerente, DatosFiscales(CondicionFiscalEmisorEnum.Monotributo));

        await accion.Should().ThrowAsync<DomainException>().WithMessage("*Consola Fiscal*");
        configuracion.CondicionFiscalEmisor.Should().Be(CondicionFiscalEmisorEnum.ResponsableInscripto);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarDatosFiscalesAsync_CambiaElCuitConComprobantesSinAutorizar_LanzaDomainExceptionSinGuardar()
    {
        var configuracion = RegistrarConfiguracionFiscal(CondicionFiscalEmisorEnum.ResponsableInscripto, CuitValido);
        RegistrarComprobantesSinAutorizar(2);

        var accion = () => _sut.CambiarDatosFiscalesAsync(IdGerente, DatosFiscales(cuit: OtroCuitValido));

        await accion.Should().ThrowAsync<DomainException>();
        configuracion.CuitEmisor.Should().Be(CuitValido);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarDatosFiscalesAsync_SoloCambiaElTopeConComprobantesSinAutorizar_LoPermiteYGuarda()
    {
        var configuracion = RegistrarConfiguracionFiscal(CondicionFiscalEmisorEnum.ResponsableInscripto, CuitValido);
        RegistrarComprobantesSinAutorizar(3);

        await _sut.CambiarDatosFiscalesAsync(IdGerente, DatosFiscales(tope: 9_000_000m));

        configuracion.TopeConsumidorFinalAnonimo.Should().Be(9_000_000m);
        configuracion.CuitEmisor.Should().Be(CuitValido);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarDatosFiscalesAsync_PorUnEncargado_LanzaOperacionNoAutorizadaSinGuardar()
    {
        RegistrarConfiguracionFiscal(CondicionFiscalEmisorEnum.ResponsableInscripto, null);

        var accion = () => _sut.CambiarDatosFiscalesAsync(IdEncargado, DatosFiscales());

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarDatosFiscalesAsync_CuitInvalido_LanzaValidationExceptionSinGuardar()
    {
        RegistrarConfiguracionFiscal(CondicionFiscalEmisorEnum.ResponsableInscripto, null);

        var accion = () => _sut.CambiarDatosFiscalesAsync(IdGerente, DatosFiscales(cuit: "20123456780"));

        await accion.Should().ThrowAsync<ValidationException>();
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // ---------- Política de facturación y datos del emisor (Módulo 5.5, VF-02, VF-14) ----------

    private static CambiarDatosFiscalesDto ConEmisor(PoliticaFacturacionEnum? politica = null)
    {
        return DatosFiscales() with
        {
            PoliticaFacturacion = politica,
            RazonSocialEmisor = "  Librería Central S.R.L.  ",
            DomicilioComercialEmisor = "Av. Corrientes 1234, CABA",
            IngresosBrutosEmisor = "901-123456-7",
            InicioActividadesEmisor = new DateOnly(2018, 3, 1)
        };
    }

    [Fact]
    public async Task ObtenerDatosFiscalesAsync_SinFilaDeConfiguracion_SugiereSiempreFacturarYSinDatosDelEmisor()
    {
        var datos = await _sut.ObtenerDatosFiscalesAsync();

        datos.PoliticaFacturacion.Should().Be(PoliticaFacturacionEnum.SiempreFacturar);
        datos.TieneDatosEmisorCompletos.Should().BeFalse();
        datos.RazonSocialEmisor.Should().BeNull();
    }

    [Fact]
    public async Task ObtenerDatosFiscalesAsync_ConPoliticaYDatosDelEmisor_LosDevuelve()
    {
        var configuracion = RegistrarConfiguracionFiscal(CondicionFiscalEmisorEnum.ResponsableInscripto, CuitValido);
        configuracion.CambiarPoliticaFacturacion(PoliticaFacturacionEnum.SegunMedioDePago);
        configuracion.CambiarDatosEmisor("Librería Central", "Calle 1", "123", new DateOnly(2018, 3, 1), new DateOnly(2026, 12, 1));

        var datos = await _sut.ObtenerDatosFiscalesAsync();

        datos.PoliticaFacturacion.Should().Be(PoliticaFacturacionEnum.SegunMedioDePago);
        datos.RazonSocialEmisor.Should().Be("Librería Central");
        datos.DomicilioComercialEmisor.Should().Be("Calle 1");
        datos.IngresosBrutosEmisor.Should().Be("123");
        datos.InicioActividadesEmisor.Should().Be(new DateOnly(2018, 3, 1));
        datos.TieneDatosEmisorCompletos.Should().BeTrue();
    }

    [Fact]
    public async Task CambiarDatosFiscalesAsync_ConPoliticaYDatosDelEmisor_LosGuardaRecortados()
    {
        var configuracion = RegistrarConfiguracionFiscal(CondicionFiscalEmisorEnum.ResponsableInscripto, CuitValido);
        RegistrarComprobantesSinAutorizar(0);

        await _sut.CambiarDatosFiscalesAsync(IdGerente, ConEmisor(PoliticaFacturacionEnum.SegunMedioDePago));

        configuracion.PoliticaFacturacion.Should().Be(PoliticaFacturacionEnum.SegunMedioDePago);
        configuracion.RazonSocialEmisor.Should().Be("Librería Central S.R.L.");
        configuracion.DomicilioComercialEmisor.Should().Be("Av. Corrientes 1234, CABA");
        configuracion.IngresosBrutosEmisor.Should().Be("901-123456-7");
        configuracion.InicioActividadesEmisor.Should().Be(new DateOnly(2018, 3, 1));
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarDatosFiscalesAsync_SinPoliticaNiDatosDelEmisor_NoLosToca()
    {
        var configuracion = RegistrarConfiguracionFiscal(CondicionFiscalEmisorEnum.ResponsableInscripto, CuitValido);
        configuracion.CambiarPoliticaFacturacion(PoliticaFacturacionEnum.SegunMedioDePago);
        configuracion.CambiarDatosEmisor("Librería Central", "Calle 1", "123", new DateOnly(2018, 3, 1), new DateOnly(2026, 12, 1));
        RegistrarComprobantesSinAutorizar(0);

        await _sut.CambiarDatosFiscalesAsync(IdGerente, DatosFiscales());

        configuracion.PoliticaFacturacion.Should().Be(PoliticaFacturacionEnum.SegunMedioDePago);
        configuracion.RazonSocialEmisor.Should().Be("Librería Central");
    }

    [Fact]
    public async Task CambiarDatosFiscalesAsync_ConComprobantesSinAutorizar_PermiteCambiarPoliticaYEmisor()
    {
        // Arrange: FE-04 solo bloquea la condición fiscal y el CUIT, no la política ni los datos del emisor
        var configuracion = RegistrarConfiguracionFiscal(CondicionFiscalEmisorEnum.ResponsableInscripto, CuitValido);
        RegistrarComprobantesSinAutorizar(2);

        // Act
        await _sut.CambiarDatosFiscalesAsync(IdGerente, ConEmisor(PoliticaFacturacionEnum.SegunMedioDePago));

        // Assert
        configuracion.PoliticaFacturacion.Should().Be(PoliticaFacturacionEnum.SegunMedioDePago);
        configuracion.TieneDatosEmisorCompletos.Should().BeTrue();
    }

    [Fact]
    public async Task CambiarDatosFiscalesAsync_PoliticaDeUnNoGerente_LanzaOperacionNoAutorizadaSinCambiar()
    {
        var configuracion = RegistrarConfiguracionFiscal(CondicionFiscalEmisorEnum.ResponsableInscripto, CuitValido);

        var accion = async () => await _sut.CambiarDatosFiscalesAsync(IdEncargado, ConEmisor(PoliticaFacturacionEnum.SegunMedioDePago));

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
        configuracion.PoliticaFacturacion.Should().Be(PoliticaFacturacionEnum.SiempreFacturar);
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task CambiarDatosFiscalesAsync_EmisorConDatosIncompletos_LanzaValidationExceptionSinGuardar()
    {
        var configuracion = RegistrarConfiguracionFiscal(CondicionFiscalEmisorEnum.ResponsableInscripto, CuitValido);
        var dto = DatosFiscales() with { RazonSocialEmisor = "Librería Central" };

        var accion = async () => await _sut.CambiarDatosFiscalesAsync(IdGerente, dto);

        await accion.Should().ThrowAsync<ValidationException>();
        configuracion.RazonSocialEmisor.Should().BeNull();
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task CambiarDatosFiscalesAsync_InicioDeActividadesFuturo_LanzaValidationExceptionSinGuardar()
    {
        RegistrarConfiguracionFiscal(CondicionFiscalEmisorEnum.ResponsableInscripto, CuitValido);
        var dto = ConEmisor() with { InicioActividadesEmisor = new DateOnly(2999, 1, 1) };

        var accion = async () => await _sut.CambiarDatosFiscalesAsync(IdGerente, dto);

        await accion.Should().ThrowAsync<ValidationException>();
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    // ---------- Perfil del monotributo (Módulo 5.7, MM-06) ----------

    [Fact]
    public async Task ObtenerPerfilMonotributoAsync_SinPerfilCargado_DevuelveNull()
    {
        RegistrarConfiguracion(RedondeoPrecioEnum.EnteroMasCercano);

        var perfil = await _sut.ObtenerPerfilMonotributoAsync();

        perfil.Should().BeNull();
    }

    [Fact]
    public async Task ObtenerPerfilMonotributoAsync_SinFilaDeConfiguracion_DevuelveNull()
    {
        var perfil = await _sut.ObtenerPerfilMonotributoAsync();

        perfil.Should().BeNull();
    }

    [Fact]
    public async Task ObtenerPerfilMonotributoAsync_ConPerfilCargado_LoDevuelve()
    {
        var configuracion = RegistrarConfiguracion(RedondeoPrecioEnum.EnteroMasCercano);
        configuracion.CambiarPerfilMonotributo('C');

        var perfil = await _sut.ObtenerPerfilMonotributoAsync();

        perfil.Should().Be(new PerfilMonotributoDto('C'));
    }

    [Fact]
    public async Task CambiarPerfilMonotributoAsync_PorUnGerente_CargaElPerfilYGuarda()
    {
        var configuracion = RegistrarConfiguracion(RedondeoPrecioEnum.EnteroMasCercano);

        await _sut.CambiarPerfilMonotributoAsync(IdGerente, new PerfilMonotributoDto('d'));

        configuracion.CategoriaMonotributoDeclarada.Should().Be('D');
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarPerfilMonotributoAsync_SinFilaDeConfiguracion_LaCreaConElIdUnico()
    {
        await _sut.CambiarPerfilMonotributoAsync(IdGerente, new PerfilMonotributoDto('A'));

        await _configuraciones.Received(1).AddAsync(
            Arg.Is<ConfiguracionComercial>(c => c.Id == ConfiguracionComercial.IdUnico
                && c.CategoriaMonotributoDeclarada == 'A'),
            Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarPerfilMonotributoAsync_PorUnNoGerente_LanzaOperacionNoAutorizadaSinCambiar()
    {
        var configuracion = RegistrarConfiguracion(RedondeoPrecioEnum.EnteroMasCercano);

        var accion = async () => await _sut.CambiarPerfilMonotributoAsync(IdEncargado, new PerfilMonotributoDto('A'));

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
        configuracion.TienePerfilMonotributo.Should().BeFalse();
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task CambiarPerfilMonotributoAsync_ConCategoriaInvalida_LanzaValidationExceptionSinGuardar()
    {
        var configuracion = RegistrarConfiguracion(RedondeoPrecioEnum.EnteroMasCercano);

        var accion = async () => await _sut.CambiarPerfilMonotributoAsync(IdGerente, new PerfilMonotributoDto('Z'));

        await accion.Should().ThrowAsync<ValidationException>();
        configuracion.TienePerfilMonotributo.Should().BeFalse();
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }
}
