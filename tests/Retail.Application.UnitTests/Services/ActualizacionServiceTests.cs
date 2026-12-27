using System.Linq.Expressions;
using System.Text.Json;
using FluentAssertions;
using NSubstitute;
using Retail.Application.DTOs.Actualizaciones;
using Retail.Application.DTOs.Sesiones;
using Retail.Application.DTOs.Sistema;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Services;
using Retail.Application.UnitTests.TestData;
using Retail.Application.Validators;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;
using Xunit;

namespace Retail.Application.UnitTests.Services;

public class ActualizacionServiceTests
{
    private static readonly JsonSerializerOptions OpcionesJson = new(JsonSerializerDefaults.Web);

    private const int IdGerente = 1;
    private const int IdEncargado = 2;
    private const string Migracion = "20261128153000_AgregarCondicionIva";
    private static readonly DateTimeOffset Ahora = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private readonly List<RegistroActualizacion> _historial = [];
    private readonly IRepository<RegistroActualizacion> _registros = Substitute.For<IRepository<RegistroActualizacion>>();
    private readonly IRepository<Usuario> _usuarios = Substitute.For<IRepository<Usuario>>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IFuenteActualizaciones _fuente = Substitute.For<IFuenteActualizaciones>();
    private readonly IVerificadorFirma _verificador = Substitute.For<IVerificadorFirma>();
    private readonly IInstaladorVersiones _instalador = Substitute.For<IInstaladorVersiones>();
    private readonly IEsquemaBaseDatos _esquema = Substitute.For<IEsquemaBaseDatos>();
    private readonly ISesionesActivas _sesiones = Substitute.For<ISesionesActivas>();
    private readonly IEquipoServidor _equipoServidor = Substitute.For<IEquipoServidor>();
    private readonly ITareaActualizacion _tarea = Substitute.For<ITareaActualizacion>();
    private PoliticaActualizaciones _politica = new("estable", true, "1.0.0");

    public ActualizacionServiceTests()
    {
        _verificador.EsValida(Arg.Any<byte[]>(), Arg.Any<byte[]>()).Returns(true);
        _instalador.ObtenerVersionActiva().Returns(VersionProducto.Parse("1.2.0"));
        _sesiones.ObtenerMantenimientoAsync(Arg.Any<CancellationToken>())
            .Returns(new EstadoMantenimientoDto { AhoraServidorUtc = Ahora.UtcDateTime });

        EsServidor(true);
        _tarea.Solicitar().Returns(true);

        _registros.FindAsync(Arg.Any<Expression<Func<RegistroActualizacion, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(ci => _historial.Where(ci.Arg<Expression<Func<RegistroActualizacion, bool>>>().Compile()).ToList());
        _registros.ListAllAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(_ => _historial.ToList());
        _registros.GetByIdAsync(Arg.Any<int>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(ci => _historial.FirstOrDefault(r => r.Id == ci.ArgAt<int>(0)));
        _registros.AddAsync(Arg.Any<RegistroActualizacion>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var registro = ci.Arg<RegistroActualizacion>();
                registro.Id = _historial.Count + 1;
                _historial.Add(registro);
                return registro;
            });

        RegistrarUsuario(IdGerente, "gerente", RolUsuarioEnum.Gerente);
        RegistrarUsuario(IdEncargado, "encargado", RolUsuarioEnum.Encargado);
        PublicarManifiesto("1.3.0");
    }

    private ActualizacionService CrearSut()
    {
        var lector = new LectorManifiesto(_fuente, _verificador, new ManifiestoActualizacionValidator());
        return new ActualizacionService(
            _registros, _usuarios, _unitOfWork, lector, _instalador, _esquema, _sesiones, _equipoServidor, _tarea, _politica, new RelojDePrueba(Ahora));
    }

    private void EsServidor(bool esServidor) =>
        _equipoServidor.ObtenerAsync(Arg.Any<CancellationToken>())
            .Returns(new InformacionServidorDto { EsEstaPc = esServidor, NombreEquipoServidor = "SERVIDOR" });

    private void RegistrarUsuario(int id, string nombreUsuario, RolUsuarioEnum rol)
    {
        var email = rol == RolUsuarioEnum.Gerente ? $"{nombreUsuario}@libreria.com" : null;
        var usuario = Usuario.Crear(nombreUsuario, "Juan", "Pérez", "hash", rol, email);
        usuario.Id = id;
        _usuarios.GetByIdAsync(id, includeDeleted: false, Arg.Any<CancellationToken>()).Returns(usuario);
    }

    private void PublicarManifiesto(string version, string? ultimaMigracion = Migracion)
    {
        var manifiesto = new ManifiestoActualizacionDto
        {
            Version = version,
            Publicado = Ahora,
            Paquete = $"paquetes/{version}/Retail-POS-win-x64.zip",
            Sha256 = new string('a', 64),
            TamanoBytes = 1000,
            UltimaMigracion = ultimaMigracion,
            Notas = "Notas de la versión"
        };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(manifiesto, OpcionesJson);
        _fuente.ObtenerManifiestoAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ManifiestoFirmadoDto(bytes, [1]));
    }

    private RegistroActualizacion AgregarAprobada()
    {
        var registro = RegistroActualizacion.Aprobar(
            VersionProducto.Parse("1.3.0"), Ahora.UtcDateTime, IdGerente, "gerente", Ahora.UtcDateTime);
        registro.Id = 5;
        _historial.Add(registro);
        return registro;
    }

    // ───────────────────── ConsultarAsync ─────────────────────

    [Fact]
    public async Task ConsultarAsync_FuncionDeshabilitada_DevuelveNuloSinConsultarLaRed()
    {
        _politica = _politica with { Habilitada = false };

        var resultado = await CrearSut().ConsultarAsync();

        resultado.Should().BeNull();
        await _fuente.DidNotReceiveWithAnyArgs().ObtenerManifiestoAsync(default!, default);
    }

    [Fact]
    public async Task ConsultarAsync_HayVersionMayor_InformaQueHayNovedadYQueRequiereMigrar()
    {
        _esquema.MigracionAplicadaAsync(Migracion, Arg.Any<CancellationToken>()).Returns(false);

        var resultado = await CrearSut().ConsultarAsync();

        resultado.Should().NotBeNull();
        resultado!.VersionInstalada.Should().Be("1.2.0");
        resultado.VersionDisponible.Should().Be("1.3.0");
        resultado.HayVersionNueva.Should().BeTrue();
        resultado.RequiereMigrar.Should().BeTrue();
        resultado.Notas.Should().Be("Notas de la versión");
        await _fuente.Received().ObtenerManifiestoAsync("estable", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConsultarAsync_BaseYaMigrada_NoRequiereMigrar()
    {
        _esquema.MigracionAplicadaAsync(Migracion, Arg.Any<CancellationToken>()).Returns(true);

        var resultado = await CrearSut().ConsultarAsync();

        resultado!.RequiereMigrar.Should().BeFalse();
    }

    [Fact]
    public async Task ConsultarAsync_VersionIgualALaInstalada_NoHayVersionNueva()
    {
        PublicarManifiesto("1.2.0");

        var resultado = await CrearSut().ConsultarAsync();

        resultado!.HayVersionNueva.Should().BeFalse();
        resultado.RequiereMigrar.Should().BeFalse();
    }

    [Fact]
    public async Task ConsultarAsync_InstalacionPlana_UsaLaVersionDeLaPolitica()
    {
        _instalador.ObtenerVersionActiva().Returns((VersionProducto?)null);
        _politica = _politica with { VersionAplicacion = "1.0.0-preview" };

        var resultado = await CrearSut().ConsultarAsync();

        resultado!.VersionInstalada.Should().Be("1.0.0-preview");
        resultado.HayVersionNueva.Should().BeTrue();
    }

    // ───────────────────── AprobarAsync ─────────────────────

    [Fact]
    public async Task AprobarAsync_GerenteConVersionVigente_CreaElRegistroAprobado()
    {
        var fecha = Ahora.UtcDateTime.AddHours(8);

        var dto = await CrearSut().AprobarAsync(IdGerente, "1.3.0", fecha, avisarTerminales: false);

        dto.Version.Should().Be("1.3.0");
        dto.Estado.Should().Be(EstadoActualizacionEnum.Aprobada);
        dto.NombreUsuarioAprobo.Should().Be("gerente");
        dto.FechaProgramadaUtc.Should().Be(fecha);
        _historial.Should().ContainSingle();
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _sesiones.DidNotReceiveWithAnyArgs().ProgramarMantenimientoAsync(default, default, default, default);
    }

    [Fact]
    public async Task AprobarAsync_NoEsGerente_LanzaOperacionNoAutorizada()
    {
        var accion = () => CrearSut().AprobarAsync(IdEncargado, "1.3.0", Ahora.UtcDateTime, false);

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
        _historial.Should().BeEmpty();
    }

    [Fact]
    public async Task AprobarAsync_VersionDistintaDeLaDelManifiesto_LanzaDomainException()
    {
        var accion = () => CrearSut().AprobarAsync(IdGerente, "1.4.0", Ahora.UtcDateTime, false);

        await accion.Should().ThrowAsync<DomainException>();
        _historial.Should().BeEmpty();
    }

    [Fact]
    public async Task AprobarAsync_VersionEscritaConPrefijo_SeConsideraIgualAlManifiesto()
    {
        var dto = await CrearSut().AprobarAsync(IdGerente, "v1.3.0", Ahora.UtcDateTime, false);

        dto.Version.Should().Be("1.3.0");
    }

    [Fact]
    public async Task AprobarAsync_VersionNoMayorQueLaInstalada_LanzaDomainException()
    {
        PublicarManifiesto("1.2.0");

        var accion = () => CrearSut().AprobarAsync(IdGerente, "1.2.0", Ahora.UtcDateTime, false);

        await accion.Should().ThrowAsync<DomainException>();
    }

    [Fact]
    public async Task AprobarAsync_YaHayOtraAprobada_LanzaDomainException()
    {
        _historial.Add(RegistroActualizacion.Aprobar(
            VersionProducto.Parse("1.2.5"), Ahora.UtcDateTime, IdGerente, "gerente", Ahora.UtcDateTime));

        var accion = () => CrearSut().AprobarAsync(IdGerente, "1.3.0", Ahora.UtcDateTime, false);

        await accion.Should().ThrowAsync<DomainException>();
        _historial.Should().ContainSingle();
    }

    [Fact]
    public async Task AprobarAsync_HayUnaFallidaPrevia_PermiteAprobar()
    {
        var previa = RegistroActualizacion.Aprobar(
            VersionProducto.Parse("1.3.0"), Ahora.UtcDateTime, IdGerente, "gerente", Ahora.UtcDateTime);
        previa.RegistrarFallo("falló", Ahora.UtcDateTime);
        _historial.Add(previa);

        var dto = await CrearSut().AprobarAsync(IdGerente, "1.3.0", Ahora.UtcDateTime, false);

        dto.Estado.Should().Be(EstadoActualizacionEnum.Aprobada);
    }

    [Fact]
    public async Task AprobarAsync_FechaPasada_LanzaDomainException()
    {
        var accion = () => CrearSut().AprobarAsync(IdGerente, "1.3.0", Ahora.UtcDateTime.AddHours(-1), false);

        await accion.Should().ThrowAsync<DomainException>();
    }

    [Fact]
    public async Task AprobarAsync_AvisarTerminales_ProgramaElMantenimientoConLosMinutosRedondeadosHaciaArriba()
    {
        var fecha = Ahora.UtcDateTime.AddMinutes(10).AddSeconds(1);

        await CrearSut().AprobarAsync(IdGerente, "1.3.0", fecha, avisarTerminales: true);

        await _sesiones.Received(1).ProgramarMantenimientoAsync(
            11,
            "Actualización a la versión 1.3.0",
            IdGerente,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AprobarAsync_AhoraConAviso_ProgramaCeroMinutos()
    {
        await CrearSut().AprobarAsync(IdGerente, "1.3.0", Ahora.UtcDateTime.AddSeconds(-20), avisarTerminales: true);

        await _sesiones.Received(1).ProgramarMantenimientoAsync(0, Arg.Any<string?>(), IdGerente, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AprobarAsync_Ahora_AvisaQueYaEstaEnCursoParaQueLasTerminalesSeCierrenEnElMomento()
    {
        var dto = await CrearSut().AprobarAsync(IdGerente, "1.3.0", fechaProgramadaUtc: null, avisarTerminales: true);

        dto.FechaProgramadaUtc.Should().Be(Ahora.UtcDateTime);
        await _sesiones.Received(1).ProgramarMantenimientoAsync(
            0, "Aplicando la actualización a la versión 1.3.0", IdGerente, Arg.Any<CancellationToken>());
        _tarea.Received(1).Solicitar();
    }

    [Fact]
    public async Task AprobarAsync_AhoraEnElServidorSinPoderIniciarLaTarea_RegistraElFalloYNoCierraNada()
    {
        _tarea.Solicitar().Returns(false);

        var accion = () => CrearSut().AprobarAsync(IdGerente, "1.3.0", fechaProgramadaUtc: null, avisarTerminales: true);

        (await accion.Should().ThrowAsync<DomainException>()).WithMessage("*registrar-tarea-actualizacion.ps1*");
        _historial.Should().ContainSingle().Which.Estado.Should().Be(EstadoActualizacionEnum.Fallida);
        await _sesiones.DidNotReceiveWithAnyArgs().ProgramarMantenimientoAsync(default, default, default, default);
    }

    [Fact]
    public async Task AprobarAsync_AhoraDesdeUnaTerminalSinPoderIniciarSuTarea_ApruebaIgual()
    {
        EsServidor(false);
        _tarea.Solicitar().Returns(false);

        var dto = await CrearSut().AprobarAsync(IdGerente, "1.3.0", fechaProgramadaUtc: null, avisarTerminales: true);

        dto.Estado.Should().Be(EstadoActualizacionEnum.Aprobada);
        await _sesiones.ReceivedWithAnyArgs(1).ProgramarMantenimientoAsync(default, default, default, default);
    }

    // ───────────────────── ObtenerAvanceAsync ─────────────────────

    [Theory]
    [InlineData("Actualización a la versión 1.3.0", 5, true, false)]
    [InlineData("Aplicando la actualización a la versión 1.3.0", 5, true, true)]
    [InlineData("Aplicando la actualización a la versión 1.3.0", 7, false, false)]
    [InlineData("Aplicando la actualización a la versión 1.3.0 · 42 % · Descargando", 7, true, true)]
    [InlineData("Aplicando la actualización a la versión 1.3.0 · 42 % · Descargando", 31, false, false)]
    [InlineData("Restauración de la base de datos", 5, false, false)]
    [InlineData(null, 5, false, false)]
    public async Task ObtenerAvanceAsync_SegunElAviso_DiceSiElServidorSigueTrabajando(
        string? motivo, int minutosDesdeElAviso, bool pendiente, bool aplicandose)
    {
        _sesiones.ObtenerMantenimientoAsync(Arg.Any<CancellationToken>()).Returns(new EstadoMantenimientoDto
        {
            AhoraServidorUtc = Ahora.UtcDateTime,
            ProgramadoParaUtc = Ahora.UtcDateTime.AddMinutes(-minutosDesdeElAviso),
            Motivo = motivo
        });

        var avance = await CrearSut().ObtenerAvanceAsync();

        avance.ServidorPendiente.Should().Be(pendiente);
        avance.AplicandoseEnElServidor.Should().Be(aplicandose);
    }

    [Fact]
    public async Task ObtenerAvanceAsync_ServidorTrabajando_DevuelveElProgresoDelAviso()
    {
        _instalador.LeerProgreso().Returns("10 % · Local");
        _sesiones.ObtenerMantenimientoAsync(Arg.Any<CancellationToken>()).Returns(new EstadoMantenimientoDto
        {
            AhoraServidorUtc = Ahora.UtcDateTime,
            ProgramadoParaUtc = Ahora.UtcDateTime,
            Motivo = "Aplicando la actualización a la versión 1.3.0 · 42 % · Descargando"
        });

        var avance = await CrearSut().ObtenerAvanceAsync();

        avance.Progreso.Should().Be(new ProgresoActualizacionDto(42, "Descargando"));
    }

    [Fact]
    public async Task ObtenerAvanceAsync_ServidorYaTermino_DevuelveElProgresoDeEstaPcYElUltimoResultado()
    {
        _instalador.LeerProgreso().Returns("10 % · Descargando");
        AgregarAprobada().RegistrarFallo("No se pudo migrar.", Ahora.UtcDateTime);

        var avance = await CrearSut().ObtenerAvanceAsync();

        avance.Progreso.Should().Be(new ProgresoActualizacionDto(10, "Descargando"));
        avance.UltimoEstado.Should().Be(EstadoActualizacionEnum.Fallida);
        avance.UltimoDetalle.Should().Be("No se pudo migrar.");
    }

    [Theory]
    [InlineData("1.0.0", false)]
    [InlineData("1.3.0", true)]
    public async Task ObtenerAvanceAsync_ComparaLaVersionActivaConLaQueEstaCorriendo(string activa, bool cambio)
    {
        _instalador.ObtenerVersionActiva().Returns(VersionProducto.Parse(activa));

        var avance = await CrearSut().ObtenerAvanceAsync();

        avance.VersionInstaladaCambio.Should().Be(cambio);
    }

    // ───────────────────── CancelarAsync ─────────────────────

    [Fact]
    public async Task CancelarAsync_Gerente_CancelaYGuarda()
    {
        var registro = AgregarAprobada();

        await CrearSut().CancelarAsync(IdGerente, 5);

        registro.Estado.Should().Be(EstadoActualizacionEnum.Cancelada);
        await _registros.Received(1).UpdateAsync(registro, Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CancelarAsync_NoEsGerente_LanzaOperacionNoAutorizada()
    {
        var registro = AgregarAprobada();

        var accion = () => CrearSut().CancelarAsync(IdEncargado, 5);

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
        registro.Estado.Should().Be(EstadoActualizacionEnum.Aprobada);
    }

    [Fact]
    public async Task CancelarAsync_RegistroInexistente_LanzaDomainException()
    {
        var accion = () => CrearSut().CancelarAsync(IdGerente, 99);

        await accion.Should().ThrowAsync<DomainException>();
    }

    [Fact]
    public async Task CancelarAsync_YaAplicada_LanzaTransicionInvalida()
    {
        var registro = AgregarAprobada();
        registro.RegistrarAplicada(null, Ahora.UtcDateTime);

        var accion = () => CrearSut().CancelarAsync(IdGerente, 5);

        await accion.Should().ThrowAsync<TransicionActualizacionInvalidaException>();
    }

    [Fact]
    public async Task CancelarAsync_MantenimientoDeEstaVersion_LoCancela()
    {
        AgregarAprobada();
        _sesiones.ObtenerMantenimientoAsync(Arg.Any<CancellationToken>()).Returns(new EstadoMantenimientoDto
        {
            AhoraServidorUtc = Ahora.UtcDateTime,
            ProgramadoParaUtc = Ahora.UtcDateTime.AddMinutes(5),
            Motivo = "Actualización a la versión 1.3.0"
        });

        await CrearSut().CancelarAsync(IdGerente, 5);

        await _sesiones.Received(1).CancelarMantenimientoAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CancelarAsync_MantenimientoDeOtroMotivo_NoLoToca()
    {
        AgregarAprobada();
        _sesiones.ObtenerMantenimientoAsync(Arg.Any<CancellationToken>()).Returns(new EstadoMantenimientoDto
        {
            AhoraServidorUtc = Ahora.UtcDateTime,
            ProgramadoParaUtc = Ahora.UtcDateTime.AddMinutes(5),
            Motivo = "Restauración de la base"
        });

        await CrearSut().CancelarAsync(IdGerente, 5);

        await _sesiones.DidNotReceive().CancelarMantenimientoAsync(Arg.Any<CancellationToken>());
    }

    // ───────────────────── ListarAsync ─────────────────────

    [Fact]
    public async Task ListarAsync_VariosRegistros_DevuelveLosMasRecientesPrimeroYRecorta()
    {
        for (var i = 1; i <= 3; i++)
        {
            var registro = RegistroActualizacion.Aprobar(
                VersionProducto.Parse($"1.{i}.0"), Ahora.UtcDateTime.AddDays(i), IdGerente, "gerente", Ahora.UtcDateTime.AddDays(i));
            registro.Id = i;
            _historial.Add(registro);
        }

        var lista = await CrearSut().ListarAsync(2);

        lista.Select(r => r.Version).Should().Equal("1.3.0", "1.2.0");
    }
}
