using Retail.Application.DTOs.Fiscal;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Common;
using Retail.Domain.Entities;
using Retail.Domain.Enums;

namespace Retail.Application.Services;

/// <summary>
/// Consulta del padrón de ARCA (Módulo 5.6). Valida el CUIT antes de salir a la red (PA-07), exige la facturación
/// activa porque la consulta se hace en nombre del CUIT del comercio (PA-16) y delega en <see cref="IArcaClient"/>.
/// No persiste nada (PA-10, PA-11); el registro de la consulta lo hace <see cref="IArcaClient"/>, porque Aplicación no depende de la librería de logging.
/// </summary>
public class PadronService : IPadronService
{
    private const string MotivoCuitInvalido = "El CUIT no es válido: revisá el número.";
    private const string MotivoFacturacionInactiva = "La consulta a ARCA requiere la facturación activa: cargá el CUIT del comercio en Ajustes.";

    private readonly IRepository<ConfiguracionComercial> _configuraciones;
    private readonly IArcaClient _arca;

    public PadronService(
        IRepository<ConfiguracionComercial> configuraciones,
        IArcaClient arca)
    {
        _configuraciones = configuraciones ?? throw new ArgumentNullException(nameof(configuraciones));
        _arca = arca ?? throw new ArgumentNullException(nameof(arca));
    }

    public async Task<bool> EstaDisponibleAsync(CancellationToken cancellationToken = default)
    {
        var configuracion = await _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken);
        return configuracion is { TieneDatosFiscales: true };
    }

    public async Task<ResultadoConsultaPadronDto> ConsultarAsync(string cuit, CancellationToken cancellationToken = default)
    {
        if (!ReglasDocumento.EsCuitValido(cuit))
        {
            return NoDisponible(MotivoCuitInvalido);
        }

        var cuitConsultado = ReglasDocumento.Normalizar(TipoDocumentoEnum.Cuit, cuit);

        var configuracion = await _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken);
        if (configuracion is not { TieneDatosFiscales: true })
        {
            return NoDisponible(MotivoFacturacionInactiva);
        }

        return await _arca.ConsultarPadronAsync(configuracion.CuitEmisor!, cuitConsultado, cancellationToken);
    }

    private static ResultadoConsultaPadronDto NoDisponible(string motivo)
    {
        return new ResultadoConsultaPadronDto { Estado = EstadoConsultaPadronEnum.NoDisponible, Motivo = motivo };
    }
}
