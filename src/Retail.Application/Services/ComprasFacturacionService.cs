using FluentValidation;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.DTOs.Monotributo.Consultas;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Application.Services.Monotributo;
using Retail.Application.Services.Reportes;
using Retail.Domain.Common;
using Retail.Domain.Entities;
using Retail.Domain.Enums;

namespace Retail.Application.Services;

/// <summary>
/// "Compras y facturación" (Módulo 5.7, MM-27). Orquesta: valida el filtro, pide a SQL los importes ya sumados por día
/// y delega el armado de la serie en <see cref="SerieComprasFacturacion"/> y la comparación en
/// <see cref="ReglasMonotributo"/>. Las consultas van en secuencia porque comparten el <c>DbContext</c>.
/// </summary>
public class ComprasFacturacionService : IComprasFacturacionService
{
    private readonly IMonotributoQueryService _consultas;
    private readonly IRepository<ConfiguracionComercial> _configuraciones;
    private readonly IRepository<Usuario> _usuarios;
    private readonly IValidator<FiltroComprasFacturacionDto> _validador;
    private readonly TimeProvider _reloj;

    public ComprasFacturacionService(
        IMonotributoQueryService consultas,
        IRepository<ConfiguracionComercial> configuraciones,
        IRepository<Usuario> usuarios,
        IValidator<FiltroComprasFacturacionDto> validador,
        TimeProvider reloj)
    {
        _consultas = consultas ?? throw new ArgumentNullException(nameof(consultas));
        _configuraciones = configuraciones ?? throw new ArgumentNullException(nameof(configuraciones));
        _usuarios = usuarios ?? throw new ArgumentNullException(nameof(usuarios));
        _validador = validador ?? throw new ArgumentNullException(nameof(validador));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    public async Task<ComprasFacturacionDto> ObtenerAsync(
        int idActor,
        FiltroComprasFacturacionDto filtro,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);

        _ = await AutorizacionGerente.ExigirAsync(
            _usuarios,
            idActor,
            "Solo un Gerente puede comparar las compras con la facturación.",
            cancellationToken);
        await _validador.ValidateAndThrowAsync(filtro, cancellationToken);

        var desdeConsulta = SerieComprasFacturacion.InicioDeConsulta(filtro);
        var facturado = await _consultas.FacturadoPorDiaAsync(desdeConsulta, filtro.Hasta, cancellationToken);
        var compras = await _consultas.ComprasPorDiaAsync(desdeConsulta, filtro.Hasta, Compra.TipoFactura, cancellationToken);
        IReadOnlyList<ImporteDiarioFila> remitos = filtro.IncluirRemitos
            ? await _consultas.ComprasPorDiaAsync(desdeConsulta, filtro.Hasta, Compra.TipoRemito, cancellationToken)
            : [];

        var filas = SerieComprasFacturacion.Armar(filtro, facturado, compras, remitos);
        var totalFacturado = SerieComprasFacturacion.TotalDelPeriodo(filtro, facturado);
        var totalCompras = SerieComprasFacturacion.TotalDelPeriodo(filtro, compras);
        var (categoria, tope) = await TopeDeReferenciaAsync(filtro, cancellationToken);

        return new ComprasFacturacionDto
        {
            GeneradoEl = _reloj.AhoraLocal(),
            Filtro = filtro,
            Filas = filas,
            TotalFacturado = totalFacturado,
            TotalComprasFacturadas = totalCompras,
            TotalRemitos = SerieComprasFacturacion.TotalDelPeriodo(filtro, remitos),
            RelacionTotal = SerieComprasFacturacion.Relacion(totalFacturado, totalCompras),
            EstadoTotal = ReglasMonotributo.EvaluarRelacionCompras(totalFacturado, totalCompras, filtro.UmbralPorcentaje),
            PeriodosConAlerta = filas.Count(f =>
                f.Estado is EstadoRelacionComprasEnum.SuperaUmbral or EstadoRelacionComprasEnum.SinFacturacion),
            CategoriaDeclarada = categoria,
            TopeCategoriaDeclarada = tope
        };
    }

    /// <summary>
    /// La categoría declarada y, solo con la ventana móvil de 12 meses, su tope anual en la escala vigente a
    /// <c>Hasta</c>: la referencia contra la que ARCA cruza las compras en la recategorización de oficio.
    /// </summary>
    private async Task<(char? Categoria, decimal? Tope)> TopeDeReferenciaAsync(
        FiltroComprasFacturacionDto filtro,
        CancellationToken cancellationToken)
    {
        var configuracion = await _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, cancellationToken);
        var categoria = configuracion?.CategoriaMonotributoDeclarada;

        var esVentanaDeArca = filtro.Modo == ModoAcumulacionEnum.VentanaMovil
            && filtro.MesesVentana == FiltroComprasFacturacionDto.MesesVentanaPorDefecto;
        if (categoria is not char letra || !esVentanaDeArca)
        {
            return (categoria, null);
        }

        var escala = await _consultas.ObtenerEscalaVigenteAsync(filtro.Hasta, cancellationToken);
        return (categoria, escala?.ObtenerCategoria(letra).TopeIngresosAnuales);
    }
}
