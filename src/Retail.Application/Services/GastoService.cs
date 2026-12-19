using FluentValidation;
using Retail.Application.DTOs.Gastos;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Entities;
using Retail.Domain.Exceptions;

namespace Retail.Application.Services;

/// <summary>
/// Casos de uso de los gastos del negocio. Orquesta: autoriza al Gerente, valida el contrato de entrada, verifica el
/// proveedor opcional y delega las invariantes en la raíz <see cref="Gasto"/>.
/// </summary>
public class GastoService : IGastoService
{
    private const string MensajeNoEsGerente = "Solo un Gerente puede administrar los gastos del negocio.";

    private readonly IRepository<Gasto> _gastos;
    private readonly IRepository<Proveedor> _proveedores;
    private readonly IRepository<Usuario> _usuarios;
    private readonly IGastoQueryService _consultas;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IValidator<DatosGastoDto> _validadorDatos;
    private readonly IValidator<FiltroGastosDto> _validadorFiltro;

    public GastoService(
        IRepository<Gasto> gastos,
        IRepository<Proveedor> proveedores,
        IRepository<Usuario> usuarios,
        IGastoQueryService consultas,
        IUnitOfWork unitOfWork,
        IValidator<DatosGastoDto> validadorDatos,
        IValidator<FiltroGastosDto> validadorFiltro)
    {
        _gastos = gastos ?? throw new ArgumentNullException(nameof(gastos));
        _proveedores = proveedores ?? throw new ArgumentNullException(nameof(proveedores));
        _usuarios = usuarios ?? throw new ArgumentNullException(nameof(usuarios));
        _consultas = consultas ?? throw new ArgumentNullException(nameof(consultas));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _validadorDatos = validadorDatos ?? throw new ArgumentNullException(nameof(validadorDatos));
        _validadorFiltro = validadorFiltro ?? throw new ArgumentNullException(nameof(validadorFiltro));
    }

    public async Task<GastoDto> RegistrarAsync(
        int idActor,
        DatosGastoDto datos,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var actor = await AutorizacionGerente.ExigirAsync(_usuarios, idActor, MensajeNoEsGerente, cancellationToken);
        await _validadorDatos.ValidateAndThrowAsync(datos, cancellationToken);
        var proveedor = await ObtenerProveedorAsync(datos.IdProveedor, cancellationToken);

        var gasto = Gasto.Registrar(
            actor.Id,
            datos.FechaEmision,
            datos.Monto,
            datos.Categoria,
            datos.Descripcion,
            datos.TipoComprobante,
            datos.NumeroComprobante,
            datos.IdProveedor);

        await _gastos.AddAsync(gasto, cancellationToken);
        await GuardarAsync(cancellationToken);

        return ADto(gasto, proveedor);
    }

    public async Task<GastoDto> CorregirAsync(
        int idActor,
        int idGasto,
        DatosGastoDto datos,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        _ = await AutorizacionGerente.ExigirAsync(_usuarios, idActor, MensajeNoEsGerente, cancellationToken);
        await _validadorDatos.ValidateAndThrowAsync(datos, cancellationToken);
        var proveedor = await ObtenerProveedorAsync(datos.IdProveedor, cancellationToken);
        var gasto = await ObtenerGastoAsync(idGasto, cancellationToken);

        gasto.Corregir(
            datos.FechaEmision,
            datos.Monto,
            datos.Categoria,
            datos.Descripcion,
            datos.TipoComprobante,
            datos.NumeroComprobante,
            datos.IdProveedor);

        await _gastos.UpdateAsync(gasto, cancellationToken);
        await GuardarAsync(cancellationToken);

        return ADto(gasto, proveedor);
    }

    public async Task AnularAsync(int idActor, int idGasto, CancellationToken cancellationToken = default)
    {
        _ = await AutorizacionGerente.ExigirAsync(_usuarios, idActor, MensajeNoEsGerente, cancellationToken);
        var gasto = await ObtenerGastoAsync(idGasto, cancellationToken);

        gasto.MarkAsDeleted();
        await _gastos.UpdateAsync(gasto, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<ListadoGastosDto> ListarAsync(
        int idActor,
        FiltroGastosDto filtro,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);

        _ = await AutorizacionGerente.ExigirAsync(_usuarios, idActor, MensajeNoEsGerente, cancellationToken);
        await _validadorFiltro.ValidateAndThrowAsync(filtro, cancellationToken);

        return await _consultas.ListarAsync(filtro, cancellationToken);
    }

    private async Task<Proveedor?> ObtenerProveedorAsync(int? idProveedor, CancellationToken cancellationToken)
    {
        if (idProveedor is null)
        {
            return null;
        }

        return await _proveedores.GetByIdAsync(idProveedor.Value, cancellationToken)
            ?? throw new DomainException($"El proveedor con Id {idProveedor.Value} no existe o fue dado de baja.");
    }

    private async Task<Gasto> ObtenerGastoAsync(int idGasto, CancellationToken cancellationToken)
    {
        return await _gastos.GetByIdAsync(idGasto, cancellationToken)
            ?? throw new DomainException($"El gasto con Id {idGasto} no existe o fue dado de baja.");
    }

    private async Task GuardarAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (RestriccionDeUnicidadException ex)
        {
            // El índice UX_GASTOS_Comprobante protege que un mismo comprobante de un proveedor no se cargue dos veces.
            throw new DomainException("Ese comprobante ya fue registrado como gasto para este proveedor.", ex);
        }
    }

    private static GastoDto ADto(Gasto gasto, Proveedor? proveedor)
    {
        return new GastoDto
        {
            IdGasto = gasto.Id,
            FechaEmision = gasto.FechaEmision,
            Monto = gasto.Monto,
            Categoria = gasto.Categoria,
            Descripcion = gasto.Descripcion,
            TipoComprobante = gasto.TipoComprobante,
            NumeroComprobante = gasto.NumeroComprobante,
            IdProveedor = gasto.IdProveedor,
            ProveedorRazonSocial = proveedor?.RazonSocial
        };
    }
}
