using FluentValidation;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Common;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.Application.Services;

/// <summary>Lee y cambia los parámetros comerciales globales (D-38).</summary>
public class ConfiguracionComercialService : IConfiguracionComercialService
{
    private readonly IRepository<ConfiguracionComercial> _configuraciones;
    private readonly IRepository<Usuario> _usuarios;
    private readonly IRepository<ComprobanteFiscal> _comprobantes;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IValidator<CambiarDatosFiscalesDto> _datosFiscalesValidator;
    private readonly IValidator<PerfilMonotributoDto> _perfilMonotributoValidator;
    private readonly TimeProvider _reloj;

    public ConfiguracionComercialService(
        IRepository<ConfiguracionComercial> configuraciones,
        IRepository<Usuario> usuarios,
        IRepository<ComprobanteFiscal> comprobantes,
        IUnitOfWork unitOfWork,
        IValidator<CambiarDatosFiscalesDto> datosFiscalesValidator,
        IValidator<PerfilMonotributoDto> perfilMonotributoValidator,
        TimeProvider reloj)
    {
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        _configuraciones = configuraciones ?? throw new ArgumentNullException(nameof(configuraciones));
        _usuarios = usuarios ?? throw new ArgumentNullException(nameof(usuarios));
        _comprobantes = comprobantes ?? throw new ArgumentNullException(nameof(comprobantes));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _datosFiscalesValidator = datosFiscalesValidator ?? throw new ArgumentNullException(nameof(datosFiscalesValidator));
        _perfilMonotributoValidator = perfilMonotributoValidator ?? throw new ArgumentNullException(nameof(perfilMonotributoValidator));
    }

    public async Task<RedondeoPrecioEnum> ObtenerRedondeoPrecioAsync(CancellationToken cancellationToken = default)
    {
        var configuracion = await _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken);

        return configuracion?.RedondeoPrecio ?? RedondeoPrecioEnum.EnteroMasCercano;
    }

    public async Task CambiarRedondeoPrecioAsync(int idActor, RedondeoPrecioEnum redondeo, CancellationToken cancellationToken = default)
    {
        var actor = idActor > 0
            ? await _usuarios.GetByIdAsync(idActor, includeDeleted: false, cancellationToken)
            : null;

        if (actor is null)
        {
            throw new OperacionNoAutorizadaException("La operación fue solicitada por un usuario inexistente o dado de baja.");
        }

        // Cambia los precios que calculará todo el sistema: es una decisión comercial del Gerente (D-38).
        if (!actor.EsGerente())
        {
            throw new OperacionNoAutorizadaException("Solo un Gerente puede cambiar el redondeo de los precios.");
        }

        var configuracion = await _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken);

        if (configuracion is null)
        {
            // La siembra la migración; si una base la perdió, se recrea en lugar de fallar.
            configuracion = new ConfiguracionComercial { Id = ConfiguracionComercial.IdUnico };
            configuracion.CambiarRedondeoPrecio(redondeo);
            await _configuraciones.AddAsync(configuracion, cancellationToken);
        }
        else
        {
            configuracion.CambiarRedondeoPrecio(redondeo);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<decimal> ObtenerPorcentajeGananciaPredeterminadoAsync(CancellationToken cancellationToken = default)
    {
        var configuracion = await _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken);

        return configuracion?.PorcentajeGananciaPredeterminado
            ?? ConfiguracionComercial.PorcentajeGananciaPredeterminadoDeFabrica;
    }

    public async Task CambiarPorcentajeGananciaPredeterminadoAsync(
        int idActor,
        decimal porcentaje,
        CancellationToken cancellationToken = default)
    {
        await AutorizacionGerente.ExigirAsync(
            _usuarios,
            idActor,
            "Solo un Gerente puede cambiar el porcentaje de ganancia predeterminado.",
            cancellationToken);

        var configuracion = await _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken);
        var esNueva = configuracion is null;
        configuracion ??= new ConfiguracionComercial { Id = ConfiguracionComercial.IdUnico };

        configuracion.CambiarPorcentajeGananciaPredeterminado(porcentaje);

        if (esNueva)
        {
            await _configuraciones.AddAsync(configuracion, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<DatosFiscalesComercioDto> ObtenerDatosFiscalesAsync(CancellationToken cancellationToken = default)
    {
        // Sin fila, rigen los valores por defecto del dominio: sin CUIT, la facturación está inactiva (FE-31).
        var configuracion = await _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken)
            ?? new ConfiguracionComercial { Id = ConfiguracionComercial.IdUnico };

        return new DatosFiscalesComercioDto
        {
            CondicionFiscalEmisor = configuracion.CondicionFiscalEmisor,
            CuitEmisor = configuracion.CuitEmisor,
            TopeConsumidorFinalAnonimo = configuracion.TopeConsumidorFinalAnonimo,
            PoliticaFacturacion = configuracion.PoliticaFacturacion,
            RazonSocialEmisor = configuracion.RazonSocialEmisor,
            DomicilioComercialEmisor = configuracion.DomicilioComercialEmisor,
            IngresosBrutosEmisor = configuracion.IngresosBrutosEmisor,
            InicioActividadesEmisor = configuracion.InicioActividadesEmisor
        };
    }

    public async Task CambiarDatosFiscalesAsync(
        int idActor,
        CambiarDatosFiscalesDto dto,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);

        await AutorizacionGerente.ExigirAsync(
            _usuarios,
            idActor,
            "Solo un Gerente puede cambiar los datos fiscales del comercio.",
            cancellationToken);
        await _datosFiscalesValidator.ValidateAndThrowAsync(dto, cancellationToken);

        var configuracion = await _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken);
        var esNueva = configuracion is null;
        configuracion ??= new ConfiguracionComercial { Id = ConfiguracionComercial.IdUnico };

        // FE-04: el tipo de un comprobante se fija al confirmar la venta. Con comprobantes sin autorizar, cambiar la
        // condición o el CUIT impediría reintentarlos. El tope, en cambio, solo afecta a ventas futuras.
        var cuit = ReglasDocumento.Normalizar(TipoDocumentoEnum.Cuit, dto.CuitEmisor);
        var cambiaLaIdentidadFiscal = configuracion.CondicionFiscalEmisor != dto.CondicionFiscalEmisor
            || configuracion.CuitEmisor != cuit;

        if (cambiaLaIdentidadFiscal)
        {
            var sinAutorizar = await _comprobantes.FindAsync(
                c => c.Estado != EstadoComprobanteFiscalEnum.Autorizado,
                cancellationToken);
            if (sinAutorizar.Count > 0)
            {
                throw new DomainException(
                    "No se puede cambiar la condición fiscal ni el CUIT mientras haya comprobantes sin autorizar. " +
                    "Regularícelos primero desde la Consola Fiscal.");
            }

            configuracion.CambiarDatosFiscales(dto.CondicionFiscalEmisor, dto.CuitEmisor);
        }

        configuracion.CambiarTopeConsumidorFinalAnonimo(dto.TopeConsumidorFinalAnonimo);

        // La política y los datos del emisor no afectan a los comprobantes ya creados: no están sujetos a FE-04.
        if (dto.PoliticaFacturacion is PoliticaFacturacionEnum politica)
        {
            configuracion.CambiarPoliticaFacturacion(politica);
        }

        if (dto.InformaDatosEmisor)
        {
            configuracion.CambiarDatosEmisor(
                dto.RazonSocialEmisor!,
                dto.DomicilioComercialEmisor!,
                dto.IngresosBrutosEmisor!,
                dto.InicioActividadesEmisor!.Value,
                DateOnly.FromDateTime(_reloj.GetLocalNow().DateTime));
        }

        if (esNueva)
        {
            await _configuraciones.AddAsync(configuracion, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<PerfilMonotributoDto?> ObtenerPerfilMonotributoAsync(CancellationToken cancellationToken = default)
    {
        var configuracion = await _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken);

        // Sin categoría declarada no hay perfil.
        if (configuracion?.CategoriaMonotributoDeclarada is not char categoria)
        {
            return null;
        }

        return new PerfilMonotributoDto(categoria);
    }

    public async Task CambiarPerfilMonotributoAsync(
        int idActor,
        PerfilMonotributoDto dto,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);

        await AutorizacionGerente.ExigirAsync(
            _usuarios,
            idActor,
            "Solo un Gerente puede cambiar el perfil del monotributo.",
            cancellationToken);
        await _perfilMonotributoValidator.ValidateAndThrowAsync(dto, cancellationToken);

        var configuracion = await _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken);
        var esNueva = configuracion is null;
        configuracion ??= new ConfiguracionComercial { Id = ConfiguracionComercial.IdUnico };

        configuracion.CambiarPerfilMonotributo(dto.Categoria);

        if (esNueva)
        {
            await _configuraciones.AddAsync(configuracion, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
