using NSubstitute;
using Retail.App.Services;
using Retail.App.ViewModels.Compras;
using Retail.Application.DTOs.Backups;
using Retail.Application.DTOs.Caja;
using Retail.Application.DTOs.Compras;
using Retail.Application.DTOs.Gastos;
using Retail.Application.DTOs.Pedidos;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.DTOs.Sesiones;
using Retail.Application.DTOs.Usuarios;
using Retail.Domain.Enums;

namespace Retail.App.UnitTests.Snapshots;

/// <summary>
/// Datos de muestra realistas de una librería para poblar las páginas de proveedores, usuarios, pedidos, importador de
/// catálogos, respaldos y caja en las capturas (<see cref="PaginasSnapshotTests"/>). Complementa a <see cref="DatosDeMuestra"/>.
/// </summary>
internal static class DatosDeMuestraPaginas
{
    /// <summary>Gastos de un mes con las tres clases de comprobante que ve la grilla: factura, remito con y sin número.</summary>
    public static ListadoGastosDto Gastos()
    {
        GastoDto Gasto(int id, int dia, decimal monto, CategoriaGastoEnum categoria, string descripcion, string tipo, string numero, string? proveedor)
        {
            return new GastoDto
            {
                IdGasto = id,
                FechaEmision = new DateTime(2026, 12, dia),
                Monto = monto,
                Categoria = categoria,
                Descripcion = descripcion,
                TipoComprobante = tipo,
                NumeroComprobante = numero,
                IdProveedor = proveedor is null ? null : id,
                ProveedorRazonSocial = proveedor
            };
        }

        IReadOnlyList<GastoDto> filas =
        [
            Gasto(6, 17, 18500m, CategoriaGastoEnum.Mantenimiento, "Service de la fotocopiadora", "FACTURA", "0003-00004512", "Servicio Técnico Copiax"),
            Gasto(5, 14, 42300m, CategoriaGastoEnum.Insumos, "Tinta y toner del mes", "FACTURA", "0001-00098231", "Insumos de Oficina Cuyo"),
            Gasto(4, 10, 9800m, CategoriaGastoEnum.Publicidad, "Carteles de promoción", "REMITO", "", null),
            Gasto(3, 8, 215000m, CategoriaGastoEnum.Alquiler, "Alquiler del local", "FACTURA", "0001-00000087", "Inmobiliaria Centro"),
            Gasto(2, 5, 31250m, CategoriaGastoEnum.ServiciosPublicos, "Luz de noviembre", "FACTURA", "0007-00123456", "Edenor S.A."),
            Gasto(1, 2, 12400m, CategoriaGastoEnum.ServiciosPublicos, "Internet", "REMITO", "0002-00000311", "Fibra Hogar")
        ];

        return new ListadoGastosDto { Filas = filas, Total = filas.Sum(f => f.Monto) };
    }

    public static IReadOnlyList<ProveedorDto> Proveedores()
    {
        return
        [
            Proveedor(1, "Distribuidora Sur S.R.L.", "30-71234567-8", "011 4567-1200", "ventas@distribuidorasur.com.ar"),
            Proveedor(2, "Papelera del Plata S.A.", "30-69876543-2", "0221 453-7788", "pedidos@papeleradelplata.com.ar"),
            Proveedor(3, "Mayorista Escolar Norte", "30-70112233-4", "0381 422-9090", "info@escolarnorte.com.ar"),
            Proveedor(4, "Útiles y Más S.A.", "30-68445566-1", "0341 430-1122", null),
            Proveedor(5, "Editorial Horizonte", "30-71998877-5", "011 4821-6600", "comercial@editorialhorizonte.com.ar"),
            Proveedor(6, "Cartonería Rosario", "30-65432109-7", null, "ventas@cartoneriarosario.com.ar"),
            Proveedor(7, "Insumos de Oficina Cuyo", "30-70987654-3", "0261 425-3344", "cuyo@insumosoficina.com.ar"),
            Proveedor(8, "Marcela Benítez (Artesanías)", "27-23456789-4", "11 5544-3322", null)
        ];
    }

    /// <summary>
    /// Tres renglones de una compra con pedido vinculado: uno cuyo costo sube respecto del vigente (el precio sube), uno
    /// sin cambio y uno agregado a mano con el buscador (sin cantidad pedida).
    /// </summary>
    public static IReadOnlyList<DetalleCompraItemViewModel> RenglonesDeCompra()
    {
        return
        [
            DetalleCompraItemViewModel.DesdeRenglonDePedido(new RenglonPedidoParaCompraDto
            {
                IdArticulo = 101,
                CodigoBarras = "7791234567011",
                DescripcionArticulo = "Cuaderno Rivadavia tapa dura 48 hojas",
                CodigoProveedor = "CUA-4801",
                Cantidad = 12,
                CostoPactado = 3200m,
                CostoReposicionActual = 3000m,
                PorcentajeGanancia = 50m,
                PrecioVentaActual = 4500m
            }),
            DetalleCompraItemViewModel.DesdeRenglonDePedido(new RenglonPedidoParaCompraDto
            {
                IdArticulo = 102,
                CodigoBarras = "7799876543210",
                DescripcionArticulo = "Resma A4 75 g 500 hojas",
                CodigoProveedor = "RES-A475",
                Cantidad = 20,
                CostoPactado = 8500m,
                CostoReposicionActual = 8500m,
                PorcentajeGanancia = 35m,
                PrecioVentaActual = 11475m
            }),
            DetalleCompraItemViewModel.DesdeArticulo(new ArticuloParaCompraDto
            {
                IdArticulo = 103,
                CodigoBarras = "7795554443332",
                Descripcion = "Lapicera Bic cristal azul",
                CostoReposicion = 450m,
                PorcentajeGanancia = 60m,
                PrecioVenta = 720m
            })
        ];
    }

    public static IReadOnlyList<UsuarioDto> Usuarios()
    {
        return
        [
            Usuario(1, "lkruzolek", "Lucas", "Kruzolek", RolUsuarioEnum.Gerente, true, false, new DateTime(2026, 8, 3)),
            Usuario(2, "pfernandez", "Pablo", "Fernandez", RolUsuarioEnum.Gerente, true, false, new DateTime(2026, 8, 3)),
            Usuario(3, "mgomez", "María Laura", "Gómez", RolUsuarioEnum.Encargado, true, false, new DateTime(2026, 8, 20)),
            Usuario(4, "jrossi", "Juan Pablo", "Rossi", RolUsuarioEnum.Cajero, true, false, new DateTime(2026, 9, 2)),
            Usuario(5, "lfernandez", "Lucía", "Fernández", RolUsuarioEnum.Cajero, true, true, new DateTime(2026, 9, 14)),
            Usuario(6, "dmolina", "Diego", "Molina", RolUsuarioEnum.Cajero, false, false, new DateTime(2026, 9, 14)),
            Usuario(7, "soporte", "Soporte", "Técnico", RolUsuarioEnum.Administrador, true, false, new DateTime(2026, 7, 28)),
            Usuario(8, "cbenitez", "Carolina", "Benítez", RolUsuarioEnum.Encargado, true, false, new DateTime(2026, 10, 5))
        ];
    }

    /// <summary>Sesiones abiertas de muestra: dos vigentes y una sin señal (la columna "Conectado en" del Gerente).</summary>
    public static IReadOnlyList<SesionActivaDto> Sesiones()
    {
        var inicio = new DateTime(2026, 11, 19, 11, 5, 0, DateTimeKind.Utc);

        return
        [
            SesionActiva(1, "lkruzolek", 1, "Oficina", inicio, inicio.AddMinutes(1), false),
            SesionActiva(2, "pfernandez", 2, "Mostrador 2", inicio.AddMinutes(20), inicio.AddMinutes(21), false),
            SesionActiva(4, "jrossi", 3, "Mostrador 1", inicio.AddHours(1), inicio.AddHours(1).AddMinutes(1), false),
            SesionActiva(8, "cbenitez", 4, "Depósito", inicio.AddHours(2), inicio.AddHours(2).AddMinutes(10), true)
        ];
    }

    private static SesionActivaDto SesionActiva(int idUsuario, string usuario, int idTerminal, string terminal, DateTime inicioUtc, DateTime latidoUtc, bool vencida)
    {
        return new SesionActivaDto
        {
            IdUsuario = idUsuario,
            NombreUsuario = usuario,
            IdTerminal = idTerminal,
            NombreTerminal = terminal,
            InicioUtc = inicioUtc,
            UltimoLatidoUtc = latidoUtc,
            Vencida = vencida
        };
    }

    public static IReadOnlyList<PedidoResumenDto> Pedidos()
    {
        return
        [
            Pedido(48, 1, "Distribuidora Sur S.R.L.", EstadoPedidoEnum.Borrador, new DateTime(2026, 10, 30, 14, 20, 0), null, null, 6, 184500m),
            Pedido(47, 2, "Papelera del Plata S.A.", EstadoPedidoEnum.Emitido, new DateTime(2026, 10, 28, 12, 5, 0), new DateTime(2026, 10, 28, 12, 40, 0), null, 3, 312000m),
            Pedido(46, 1, "Distribuidora Sur S.R.L.", EstadoPedidoEnum.Emitido, new DateTime(2026, 10, 27, 9, 30, 0), new DateTime(2026, 10, 27, 10, 0, 0), null, 12, 96750m),
            Pedido(45, 3, "Mayorista Escolar Norte", EstadoPedidoEnum.Recibido, new DateTime(2026, 10, 22, 16, 0, 0), new DateTime(2026, 10, 22, 16, 15, 0), new DateTime(2026, 10, 26, 11, 0, 0), 9, 540200m),
            Pedido(44, 5, "Editorial Horizonte", EstadoPedidoEnum.Recibido, new DateTime(2026, 10, 18, 10, 45, 0), new DateTime(2026, 10, 18, 11, 0, 0), new DateTime(2026, 10, 23, 15, 30, 0), 4, 227800m),
            Pedido(43, 4, "Útiles y Más S.A.", EstadoPedidoEnum.Cancelado, new DateTime(2026, 10, 15, 13, 10, 0), null, new DateTime(2026, 10, 15, 13, 40, 0), 2, 38400m),
            Pedido(42, 2, "Papelera del Plata S.A.", EstadoPedidoEnum.Recibido, new DateTime(2026, 10, 9, 8, 50, 0), new DateTime(2026, 10, 9, 9, 10, 0), new DateTime(2026, 10, 14, 17, 0, 0), 7, 418900m),
            Pedido(41, 6, "Cartonería Rosario", EstadoPedidoEnum.Cancelado, new DateTime(2026, 10, 6, 15, 25, 0), new DateTime(2026, 10, 6, 15, 50, 0), new DateTime(2026, 10, 8, 9, 0, 0), 5, 121300m)
        ];
    }

    /// <summary>El detalle del primer pedido de <see cref="Pedidos"/> (el borrador #48): tres renglones editables.</summary>
    public static PedidoDetalleDto DetalleDeBorrador()
    {
        return new PedidoDetalleDto
        {
            IdPedido = 48,
            IdProveedor = 1,
            RazonSocialProveedor = "Distribuidora Sur S.R.L.",
            Estado = EstadoPedidoEnum.Borrador,
            FechaCreacion = new DateTime(2026, 10, 30, 14, 20, 0),
            CantidadRenglones = 3,
            TotalEstimado = 184500m,
            Renglones =
            [
                RenglonDePedido(10, 1, "DS-CU-001", "Cuaderno Rivadavia ABC 50 hojas rayado", 12, 1110m),
                RenglonDePedido(11, 2, "DS-LA-014", "Lápiz negro Faber-Castell HB x12", 6, 3300m),
                RenglonDePedido(12, 3, "DS-BI-203", "Birome Bic Cristal azul caja x50", 2, 9800m)
            ]
        };
    }

    private static RenglonPedidoDto RenglonDePedido(int idCatalogo, int idArticulo, string codigo, string descripcion, int cantidad, decimal costo)
    {
        return new RenglonPedidoDto
        {
            IdCatalogoProveedor = idCatalogo,
            IdArticulo = idArticulo,
            CodigoProveedor = codigo,
            Descripcion = descripcion,
            Cantidad = cantidad,
            CostoPactado = costo,
            Subtotal = cantidad * costo
        };
    }

    public static IReadOnlyList<CatalogoProveedorDto> CatalogoProveedor()
    {
        var hoy = new DateTime(2026, 10, 28);
        return
        [
            ItemCatalogo(1, "DS-CU-001", "7790001000011", "Cuaderno Rivadavia ABC 50 hojas rayado", 1110m, hoy, true, true, 1, "Cuaderno Rivadavia ABC 50 hojas rayado", 1850m, 42, "Cuadernos", "Rivadavia"),
            ItemCatalogo(2, "DS-LA-014", "7790002000028", "Lápiz negro Faber-Castell HB x12", 3300m, hoy, true, true, 2, "Lápiz negro Faber-Castell HB", 320m, 8, "Lápices", "Faber-Castell"),
            ItemCatalogo(3, "DS-BI-203", "7790004000042", "Birome Bic Cristal azul caja x50", 9800m, hoy, true, false, 4, "Birome Bic Cristal azul", 280m, 150, "Lapiceras y bolígrafos", "Bic"),
            ItemCatalogo(4, "DS-CU-007", "7790001000059", "Cuaderno Rivadavia ABC 100 hojas cuadriculado", 1740m, hoy, false, false, null, null, null, null, "Cuadernos", "Rivadavia"),
            ItemCatalogo(5, "DS-MA-031", "7790007000080", "Marcador Sharpie punta fina negro", 1250m, hoy, false, false, null, null, null, null, null, "Sharpie"),
            ItemCatalogo(6, "DS-CO-044", "7790006000073", "Corrector líquido Bic Wite-Out", 570m, hoy, true, true, 9, "Corrector líquido Bic Wite-Out", 950m, 18, "Correctores", "Bic"),
            ItemCatalogo(7, "DS-CA-090", null, "Carpeta oficio 3 anillos lomo ancho", 2100m, hoy, false, false, null, null, null, null, null, null, pendiente: true),
            ItemCatalogo(8, "DS-RE-012", "7790003000035", "Resma A4 Autor 75g x 500 hojas", 4500m, hoy, true, true, 3, "Resma A4 Autor 75g x 500 hojas", 6900m, 0, null, null),
            ItemCatalogo(9, "DS-TI-055", "7790008000097", "Tijera escolar punta redonda 13 cm", 890m, hoy, false, false, null, null, null, null, null, null, pendiente: true, manual: true)
        ];
    }

    /// <summary>El puerto "esta PC es el servidor" con la respuesta pedida (la pantalla de Respaldos lo consulta al cargar).</summary>
    public static Retail.Application.Interfaces.Infrastructure.IEquipoServidor EquipoServidor(bool esEstaPc = true, string nombre = "PC-SERVIDOR")
    {
        var equipo = Substitute.For<Retail.Application.Interfaces.Infrastructure.IEquipoServidor>();
        equipo.ObtenerAsync(Arg.Any<CancellationToken>())
            .Returns(new Retail.Application.DTOs.Sistema.InformacionServidorDto { EsEstaPc = esEstaPc, NombreEquipoServidor = nombre });
        return equipo;
    }

    /// <summary>Orquestador de mantenimiento con servicios simulados, para las pantallas que solo lo reciben.</summary>
    public static OrquestadorMantenimiento OrquestadorDeMantenimiento()
    {
        return new OrquestadorMantenimiento(
            Substitute.For<Retail.Application.Interfaces.Services.IRestauracionService>(),
            Substitute.For<Retail.Application.Interfaces.Services.ISesionService>(),
            Substitute.For<IBackupDialogService>());
    }

    public static IReadOnlyList<RegistroBackupDto> Copias()
    {
        return
        [
            Copia(1, TipoBackupEnum.Manual, EstadoBackupEnum.Verificado, "lkruzolek", new DateTime(2026, 10, 30, 18, 5, 0), 48L * 1024 * 1024, true),
            Copia(2, TipoBackupEnum.Automatico, EstadoBackupEnum.Verificado, "Sistema", new DateTime(2026, 10, 30, 3, 0, 0), 47L * 1024 * 1024, true),
            Copia(3, TipoBackupEnum.Automatico, EstadoBackupEnum.Exitoso, "Sistema", new DateTime(2026, 10, 29, 3, 0, 0), 47L * 1024 * 1024, true),
            Copia(4, TipoBackupEnum.PreRestauracion, EstadoBackupEnum.Verificado, "pfernandez", new DateTime(2026, 10, 27, 11, 20, 0), 45L * 1024 * 1024, true),
            Copia(5, TipoBackupEnum.Automatico, EstadoBackupEnum.Fallido, "Sistema", new DateTime(2026, 10, 26, 3, 0, 0), null, false),
            Copia(6, TipoBackupEnum.PreMigracion, EstadoBackupEnum.Exitoso, "Sistema", new DateTime(2026, 10, 20, 9, 45, 0), 41L * 1024 * 1024, true),
            Copia(7, TipoBackupEnum.Manual, EstadoBackupEnum.ArchivoPurgado, "lkruzolek", new DateTime(2026, 9, 12, 17, 30, 0), 39L * 1024 * 1024, false),
            Copia(8, TipoBackupEnum.Automatico, EstadoBackupEnum.EnCurso, "Sistema", new DateTime(2026, 10, 31, 3, 0, 0), null, false)
        ];
    }

    public static RegistroRestauracionDto UltimaRestauracion()
    {
        return new RegistroRestauracionDto
        {
            Referencia = Guid.NewGuid(),
            Fecha = new DateTime(2026, 10, 27, 14, 25, 0),
            Origen = OrigenRestauracionEnum.Aplicacion,
            NombreUsuario = "pfernandez",
            NombreOperador = "mgomez",
            ReferenciaCopia = Guid.NewGuid(),
            RutaArchivo = @"C:\RetailData\Backups\Retail_20261020.bak",
            TuvoCopiaPrevia = true,
            BaseAnterior = "Retail_anterior"
        };
    }

    /// <summary>Sesión de muestra para la pantalla de Caja: quién mira y si es Gerente.</summary>
    public static ICurrentUserSession Sesion(int idUsuario, bool esGerente)
    {
        var sesion = Substitute.For<ICurrentUserSession>();
        sesion.IdUsuario.Returns(idUsuario);
        sesion.EsGerente.Returns(esGerente);
        return sesion;
    }

    /// <summary>Turno de otro cajero (Ana Pérez) abierto en esta terminal: el que ve un cajero o un Gerente que no lo abrió.</summary>
    public static TurnoCajaDto TurnoAjeno()
    {
        return TurnoAbierto() with
        {
            IdTurno = 118,
            IdUsuario = 9,
            NombreUsuario = "Ana Pérez",
            NombreTerminal = "Mostrador 1"
        };
    }

    /// <summary>Turnos abiertos en otras terminales, como los lista un Gerente (MT-14).</summary>
    public static IReadOnlyList<TurnoAbiertoDto> TurnosEnOtrasTerminales()
    {
        return
        [
            new TurnoAbiertoDto
            {
                IdTurno = 119,
                IdTerminal = 2,
                NombreTerminal = "Mostrador 2",
                IdUsuario = 5,
                NombreCajero = "Luis Díaz",
                FechaApertura = new DateTime(2026, 11, 18, 14, 5, 0),
                SaldoTeoricoEfectivo = 91400m,
                TotalVentasElectronicas = 48200m,
                CantidadVentas = 23
            },
            new TurnoAbiertoDto
            {
                IdTurno = 120,
                IdTerminal = 3,
                NombreTerminal = "Depósito",
                IdUsuario = 6,
                NombreCajero = "Marta Gómez",
                FechaApertura = new DateTime(2026, 11, 19, 8, 45, 0),
                SaldoTeoricoEfectivo = 35200m,
                TotalVentasElectronicas = 12900m,
                CantidadVentas = 9
            }
        ];
    }

    public static TurnoCajaDto TurnoAbierto()
    {
        return new TurnoCajaDto
        {
            IdTurno = 112,
            IdUsuario = 4,
            NombreUsuario = "jrossi",
            IdTerminal = 1,
            NombreTerminal = "Mostrador 1",
            FechaApertura = new DateTime(2026, 10, 31, 8, 30, 0),
            SaldoInicial = 20000m,
            TotalVentasEfectivo = 184350m,
            TotalIngresosEfectivo = 15000m,
            TotalEgresosEfectivo = 32500m,
            SaldoTeoricoEfectivo = 186850m,
            TotalVentasElectronicas = 252900m,
            Estado = EstadoTurnoEnum.Abierto
        };
    }

    private static ProveedorDto Proveedor(int id, string razonSocial, string cuit, string? telefono, string? email)
    {
        return new ProveedorDto
        {
            IdProveedor = id,
            RazonSocial = razonSocial,
            Cuit = cuit,
            Telefono = telefono,
            Email = email
        };
    }

    private static UsuarioDto Usuario(
        int id,
        string nombreUsuario,
        string nombre,
        string apellido,
        RolUsuarioEnum rol,
        bool activo,
        bool bloqueada,
        DateTime creado)
    {
        return new UsuarioDto
        {
            IdUsuario = id,
            NombreUsuario = nombreUsuario,
            Nombre = nombre,
            Apellido = apellido,
            Rol = rol,
            Activo = activo,
            EstaBloqueada = bloqueada,
            CreatedAt = creado
        };
    }

    private static PedidoResumenDto Pedido(
        int id,
        int idProveedor,
        string razonSocial,
        EstadoPedidoEnum estado,
        DateTime creacion,
        DateTime? emision,
        DateTime? cierre,
        int renglones,
        decimal total)
    {
        return new PedidoResumenDto
        {
            IdPedido = id,
            IdProveedor = idProveedor,
            RazonSocialProveedor = razonSocial,
            Estado = estado,
            FechaCreacion = creacion,
            FechaEmision = emision,
            FechaCierre = cierre,
            CantidadRenglones = renglones,
            TotalEstimado = total
        };
    }

    private static CatalogoProveedorDto ItemCatalogo(
        int id,
        string codigoProveedor,
        string? codigoBarras,
        string descripcion,
        decimal costo,
        DateTime actualizado,
        bool vinculado,
        bool coincide,
        int? idArticulo,
        string? nombreArticulo,
        decimal? precioVenta,
        int? stock,
        string? categoriaSugerida = null,
        string? marcaSugerida = null,
        bool pendiente = false,
        bool manual = false)
    {
        return new CatalogoProveedorDto
        {
            Id = id,
            IdProveedor = 1,
            ProveedorRazonSocial = "Distribuidora Sur S.R.L.",
            CodigoProveedor = codigoProveedor,
            CodigoBarras = codigoBarras,
            DescripcionProveedor = descripcion,
            CostoReposicion = costo,
            FechaActualizacion = actualizado,
            EstaVinculado = vinculado,
            CoincideConArticuloTienda = coincide,
            IdArticuloVinculado = idArticulo,
            NombreArticuloTienda = nombreArticulo,
            PrecioVentaTienda = precioVenta,
            StockActualTienda = stock,
            CategoriaSugerida = categoriaSugerida,
            MarcaSugerida = marcaSugerida,
            EsCargaManual = manual,
            FechaClasificacion = pendiente ? null : actualizado
        };
    }

    private static RegistroBackupDto Copia(
        int id,
        TipoBackupEnum tipo,
        EstadoBackupEnum estado,
        string operador,
        DateTime inicio,
        long? tamanoBytes,
        bool restaurable)
    {
        return new RegistroBackupDto
        {
            IdRegistroBackup = id,
            Referencia = Guid.NewGuid(),
            Tipo = tipo,
            Estado = estado,
            Operador = operador,
            FechaInicio = inicio,
            RutaArchivo = $@"C:\RetailData\Backups\Retail_{inicio:yyyyMMdd_HHmm}.bak",
            TamanoBytes = tamanoBytes,
            MensajeError = estado == EstadoBackupEnum.Fallido ? "No hay espacio suficiente en el disco de destino." : null,
            EsRestaurable = restaurable
        };
    }
}
