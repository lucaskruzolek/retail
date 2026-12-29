using FluentValidation;
using Retail.Application.DTOs.Compras;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.Application.Services;

/// <summary>
/// Implementación del caso de uso de Compras a Proveedores (RF-19, RF-21).
/// Orquesta el registro transaccional ACID de facturas y remitos, el incremento de stock físico
/// y el recálculo automático de precios de venta por markup en el artículo adquirido y sus
/// presentaciones derivadas.
/// </summary>
public class CompraService : ICompraService
{
    private readonly IRepository<Compra> _compraRepository;
    private readonly IRepository<Articulo> _articuloRepository;
    private readonly IRepository<Proveedor> _proveedorRepository;
    private readonly IRepository<Usuario> _usuarioRepository;
    private readonly IRepository<Pedido> _pedidoRepository;
    private readonly IArticuloQueryService _articuloQueryService;
    private readonly ICatalogoProveedorQueryService _catalogoQueryService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IValidator<CrearCompraDto> _validator;
    private readonly IConfiguracionComercialService _configuracionComercial;

    public CompraService(
        IRepository<Compra> compraRepository,
        IRepository<Articulo> articuloRepository,
        IRepository<Proveedor> proveedorRepository,
        IRepository<Usuario> usuarioRepository,
        IRepository<Pedido> pedidoRepository,
        IArticuloQueryService articuloQueryService,
        ICatalogoProveedorQueryService catalogoQueryService,
        IUnitOfWork unitOfWork,
        IValidator<CrearCompraDto> validator,
        IConfiguracionComercialService configuracionComercial)
    {
        _compraRepository = compraRepository ?? throw new ArgumentNullException(nameof(compraRepository));
        _articuloRepository = articuloRepository ?? throw new ArgumentNullException(nameof(articuloRepository));
        _proveedorRepository = proveedorRepository ?? throw new ArgumentNullException(nameof(proveedorRepository));
        _usuarioRepository = usuarioRepository ?? throw new ArgumentNullException(nameof(usuarioRepository));
        _pedidoRepository = pedidoRepository ?? throw new ArgumentNullException(nameof(pedidoRepository));
        _articuloQueryService = articuloQueryService ?? throw new ArgumentNullException(nameof(articuloQueryService));
        _catalogoQueryService = catalogoQueryService ?? throw new ArgumentNullException(nameof(catalogoQueryService));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _configuracionComercial = configuracionComercial ?? throw new ArgumentNullException(nameof(configuracionComercial));
    }

    /// <inheritdoc/>
    public async Task<CompraResponseDto> RegistrarCompraAsync(
        CrearCompraDto dto,
        CancellationToken cancellationToken = default)
    {
        // ── FASE 1: Validación de contrato de entrada ─────────────────────────
        await _validator.ValidateAndThrowAsync(dto, cancellationToken);

        // ── FASE 2: Verificación de existencia de referencias ─────────────────
        var proveedor = await _proveedorRepository.GetByIdAsync(dto.IdProveedor, cancellationToken)
            ?? throw new DomainException($"El proveedor con Id {dto.IdProveedor} no existe o fue dado de baja.");

        _ = await _usuarioRepository.GetByIdAsync(dto.IdUsuario, cancellationToken)
            ?? throw new DomainException($"El usuario con Id {dto.IdUsuario} no existe o fue dado de baja.");

        // C-1: Verificar que el comprobante no esté registrado antes de cargar artículos.
        var comprobanteExiste = (await _compraRepository.FindAsync(
            c => c.IdProveedor == dto.IdProveedor
                 && c.TipoComprobante == dto.TipoComprobante.Trim()
                 && c.NumeroComprobante == dto.NumeroComprobante.Trim(),
            cancellationToken)).Count > 0;

        if (comprobanteExiste)
        {
            throw new DomainException(
                $"El comprobante {dto.TipoComprobante.Trim()} Nro. {dto.NumeroComprobante.Trim()} " +
                $"ya fue registrado para este proveedor.");
        }

        // ── FASE 2b: Verificación y transición del Pedido de Origen (P2 / §5.3) ──
        if (dto.IdPedidoOrigen.HasValue)
        {
            var pedido = await _pedidoRepository.GetByIdAsync(dto.IdPedidoOrigen.Value, cancellationToken)
                ?? throw new DomainException($"El pedido con Id {dto.IdPedidoOrigen.Value} no existe o fue dado de baja.");

            if (pedido.IdProveedor != dto.IdProveedor)
            {
                throw new DomainException("El pedido seleccionado no corresponde al proveedor de la compra.");
            }

            // Invocar MarcarRecibido() antes de modificar artículos (si no está Emitido, lanza TransicionPedidoInvalidaException).
            pedido.MarcarRecibido();

            // Decisión E2 de L1 / A-13: siempre llamar a UpdateAsync del pedido antes de guardar.
            await _pedidoRepository.UpdateAsync(pedido, cancellationToken);
        }

        // ── FASE 3: Pre-carga optimizada de artículos y sus derivadas (RF-21) ─
        var idsArticulos = dto.Items.Select(i => i.IdArticulo).Distinct().ToHashSet();

        // Carga los artículos adquiridos con tracking para poder mutar stock y costos.
        var articulosCargados = await _articuloRepository.FindAsync(
            a => idsArticulos.Contains(a.Id),
            cancellationToken);

        // C-3: Diccionario O(1) por IdArticulo; evita recorrer la lista por cada renglón (AGENTS.md §Ley 8).
        var articulosPorId = articulosCargados.ToDictionary(a => a.Id);

        // Valida que todos los artículos solicitados existan y no sean servicios.
        foreach (var item in dto.Items)
        {
            if (!articulosPorId.TryGetValue(item.IdArticulo, out var articuloValidacion))
            {
                throw new DomainException($"El artículo con Id {item.IdArticulo} no existe o fue dado de baja.");
            }

            if (articuloValidacion.EsServicio)
            {
                throw new DomainException($"El artículo '{articuloValidacion.Descripcion}' es un servicio y no puede formar parte de una compra física.");
            }

            if (articuloValidacion.EsDerivado)
            {
                throw new DomainException($"El artículo '{articuloValidacion.Descripcion}' es una presentación derivada: su stock se obtiene fraccionando el artículo de origen, no comprándolo (RF-21).");
            }
        }

        // Pre-carga las presentaciones derivadas de los artículos adquiridos para la propagación (RF-21).
        // Se carga con tracking porque RecalcularCostoDesdeOrigen muta CostoReposicion y PrecioVenta.
        var presentacionesDerivadas = await _articuloRepository.FindAsync(
            a => a.IdArticuloOrigen.HasValue && idsArticulos.Contains(a.IdArticuloOrigen.Value),
            cancellationToken);

        // Índice para O(1) en el bucle interno: presentaciones agrupadas por IdArticuloOrigen.
        var presentacionesPorOrigen = presentacionesDerivadas
            .GroupBy(a => a.IdArticuloOrigen!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        // Política global de redondeo del precio (D-38), leída una vez antes de modificar artículos.
        var redondeo = await _configuracionComercial.ObtenerRedondeoPrecioAsync(cancellationToken);

        // ── FASE 4: Construcción del Agregado Compra (método fábrica DDD) ─────
        var compra = Compra.Registrar(
            dto.IdProveedor,
            dto.IdUsuario,
            dto.TipoComprobante,
            dto.NumeroComprobante,
            dto.FechaEmision,
            dto.IdPedidoOrigen,
            proveedor.RecargoFacturaPorcentaje);

        // ── FASE 5: Bucle atómico de renglones — stock, costos y precios ──────
        var articulosActualizados = 0;

        foreach (var item in dto.Items)
        {
            // C-3: Lookup O(1) desde el diccionario armado en FASE 3.
            var articulo = articulosPorId[item.IdArticulo];

            // 5a. Agregar renglón al agregado Compra (calcula subtotales internamente).
            compra.AgregarDetalle(item.IdArticulo, item.Cantidad, item.CostoUnitario);

            // 5b. Incrementar el stock físico (el dominio valida cantidad > 0 y rechaza servicios).
            articulo.IncrementarStock(item.Cantidad);

            // 5c. Recalcular precio de venta si el costo de reposición cambió (RF-19).
            if (item.CostoUnitario != articulo.CostoReposicion)
            {
                articulo.ActualizarCostoYRecalcularPrecio(item.CostoUnitario, redondeo);
                articulosActualizados++;

                // 5d. Propagar el nuevo costo a las presentaciones derivadas (RF-21).
                if (presentacionesPorOrigen.TryGetValue(articulo.Id, out var derivadas))
                {
                    foreach (var derivada in derivadas)
                    {
                        // RecalcularCostoDesdeOrigen usa internamente UnidadesPorOrigen.
                        derivada.RecalcularCostoDesdeOrigen(articulo.CostoReposicion, redondeo);
                        await _articuloRepository.UpdateAsync(derivada, cancellationToken);
                    }
                }
            }

            await _articuloRepository.UpdateAsync(articulo, cancellationToken);
        }

        // ── FASE 6: Persistencia atómica ACID en un único SaveChanges ─────────
        await _compraRepository.AddAsync(compra, cancellationToken);
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (RestriccionDeUnicidadException ex) when (ex.CorrespondeAIndice("UX_COMPRAS_PedidoOrigen"))
        {
            // Otra terminal recibió el mismo pedido entre la comprobación de su estado y el guardado.
            throw new DomainException("El pedido seleccionado ya fue recibido con otra compra.", ex);
        }
        catch (RestriccionDeUnicidadException ex)
        {
            // Otra terminal registró el mismo comprobante entre la comprobación (C-1) y el guardado.
            throw new DomainException(
                $"El comprobante {dto.TipoComprobante.Trim()} Nro. {dto.NumeroComprobante.Trim()} " +
                $"ya fue registrado para este proveedor.",
                ex);
        }

        // C-4 (D-15): Liberar entidades tras guardar. La siguiente compra desde esta pantalla cargará
        // stock y row_version frescos y no chocará con un conflicto falso (mismo patrón que VentaService).
        _unitOfWork.DescartarCambios();

        // ── FASE 7: Proyección a DTO de respuesta ─────────────────────────────
        return new CompraResponseDto
        {
            IdCompra = compra.Id,
            IdProveedor = compra.IdProveedor,
            ProveedorRazonSocial = proveedor.RazonSocial,
            IdPedidoOrigen = compra.IdPedidoOrigen,
            TipoComprobante = compra.TipoComprobante,
            NumeroComprobante = compra.NumeroComprobante,
            FechaEmision = compra.FechaEmision,
            Subtotal = compra.Subtotal,
            Total = compra.Total,
            RecargoPorcentaje = compra.RecargoPorcentaje,
            RecargoMonto = compra.RecargoMonto,
            ArticulosActualizados = articulosActualizados,
            Items = dto.Items,
        };
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ResultadoBusquedaCompraDto>> BuscarArticulosAsync(
        string termino,
        int idProveedor,
        int limite = 15,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(termino))
        {
            return [];
        }

        var texto = termino.Trim();
        var articulos = await _articuloQueryService.BuscarParaCompraAsync(texto, idProveedor, limite, cancellationToken);

        var sinIncorporar = (await _catalogoQueryService.ObtenerCatalogoPaginadoAsync(
            new ConsultaCatalogoProveedorDto
            {
                IdProveedor = idProveedor,
                TerminoBusqueda = texto,
                EstadoVinculacion = EstadoVinculacionCatalogoEnum.SinIncorporar,
                TamañoPagina = Math.Max(1, limite)
            },
            cancellationToken)).Items;

        // Un ítem sin vincular cuyo código de barras ya tiene un artículo no es un producto nuevo: se ofrece ese
        // artículo, porque darlo de alta otra vez chocaría con el código.
        var codigos = sinIncorporar
            .Where(i => i.CoincideConArticuloTienda)
            .Select(i => i.CodigoBarras!)
            .Distinct()
            .ToList();
        var porCodigo = codigos.Count == 0
            ? null
            : await _articuloQueryService.ObtenerParaCompraPorCodigosAsync(codigos, cancellationToken);

        var ofrecidos = articulos.ToList();
        var nuevos = new List<CatalogoProveedorDto>();
        foreach (var item in sinIncorporar)
        {
            if (porCodigo is not null && item.CodigoBarras is not null && porCodigo.TryGetValue(item.CodigoBarras, out var existente))
            {
                if (ofrecidos.All(a => a.IdArticulo != existente.IdArticulo))
                {
                    ofrecidos.Add(existente);
                }
            }
            else
            {
                nuevos.Add(item);
            }
        }

        return
        [
            .. ofrecidos.Select(a => new ResultadoBusquedaCompraDto { Articulo = a }),
            .. nuevos.Select(i => new ResultadoBusquedaCompraDto { ItemCatalogo = i })
        ];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CompraResponseDto>> ListarComprasAsync(
        CancellationToken cancellationToken = default)
    {
        // Lectura proyectada sin tracking. Se carga con navegación al proveedor para mostrar la razón social.
        var compras = await _compraRepository.ListAllAsync(cancellationToken);

        return compras
            .Select(c => new CompraResponseDto
            {
                IdCompra = c.Id,
                IdProveedor = c.IdProveedor,
                ProveedorRazonSocial = c.Proveedor?.RazonSocial,
                IdPedidoOrigen = c.IdPedidoOrigen,
                TipoComprobante = c.TipoComprobante,
                NumeroComprobante = c.NumeroComprobante,
                FechaEmision = c.FechaEmision,
                Subtotal = c.Subtotal,
                Total = c.Total,
                RecargoPorcentaje = c.RecargoPorcentaje,
                RecargoMonto = c.RecargoMonto,
                ArticulosActualizados = 0, // No disponible en consultas de listado.
                Items = Array.Empty<DetalleCompraDto>(),
            })
            .ToList()
            .AsReadOnly();
    }

    /// <inheritdoc/>
    public async Task<CompraResponseDto?> ObtenerCompraPorIdAsync(
        int idCompra,
        CancellationToken cancellationToken = default)
    {
        var compra = await _compraRepository.GetByIdAsync(idCompra, cancellationToken);

        if (compra is null)
        {
            return null;
        }

        return new CompraResponseDto
        {
            IdCompra = compra.Id,
            IdProveedor = compra.IdProveedor,
            ProveedorRazonSocial = compra.Proveedor?.RazonSocial,
            IdPedidoOrigen = compra.IdPedidoOrigen,
            TipoComprobante = compra.TipoComprobante,
            NumeroComprobante = compra.NumeroComprobante,
            FechaEmision = compra.FechaEmision,
            Subtotal = compra.Subtotal,
            Total = compra.Total,
            RecargoPorcentaje = compra.RecargoPorcentaje,
            RecargoMonto = compra.RecargoMonto,
            ArticulosActualizados = 0,
            Items = compra.Detalles
                .Select(d => new DetalleCompraDto
                {
                    IdArticulo = d.IdArticulo,
                    Cantidad = d.Cantidad,
                    CostoUnitario = d.CostoUnitario,
                })
                .ToList()
                .AsReadOnly(),
        };
    }
}
