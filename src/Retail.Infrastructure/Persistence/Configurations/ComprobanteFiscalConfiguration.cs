using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Retail.Domain.Entities;

namespace Retail.Infrastructure.Persistence.Configurations;

/// <summary>
/// Mapeo de <see cref="ComprobanteFiscal"/> a COMPROBANTES_FISCALES (RF-16, RF-17). Es una raíz de agregado con
/// repositorio propio (FE-16) que referencia a la venta solo por identidad, sin navegación.
/// </summary>
public class ComprobanteFiscalConfiguration : IEntityTypeConfiguration<ComprobanteFiscal>
{
    public void Configure(EntityTypeBuilder<ComprobanteFiscal> builder)
    {
        builder.ToTable("COMPROBANTES_FISCALES", t =>
        {
            // Punto de venta de ARCA de 1 a 99999 y numeración desde 1. El número es nulo mientras no se reservó: como
            // un CHECK da "verdadero" ante UNKNOWN, la rama IS NULL deja explícito que ese caso es válido.
            t.HasCheckConstraint(
                "CK_COMPROBANTES_FISCALES_Numeracion",
                "[punto_venta] BETWEEN 1 AND 99999 AND ([numero_comprobante] IS NULL OR [numero_comprobante] >= 1)");

            // LQ-17: documenta una venta o una liquidación, nunca ambas ni ninguna.
            t.HasCheckConstraint(
                "CK_COMPROBANTES_FISCALES_Origen",
                "([id_venta] IS NULL AND [id_liquidacion] IS NOT NULL) OR ([id_venta] IS NOT NULL AND [id_liquidacion] IS NULL)");
        });

        builder.HasKey(cf => cf.Id);

        builder.Property(cf => cf.Id)
            .HasColumnName("id_comprobante");

        builder.Property(cf => cf.IdVenta)
            .HasColumnName("id_venta");

        builder.Property(cf => cf.IdLiquidacion)
            .HasColumnName("id_liquidacion");

        builder.Property(cf => cf.TipoComprobante)
            .HasColumnName("tipo_comprobante")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(cf => cf.PuntoVenta)
            .HasColumnName("punto_venta")
            .IsRequired();

        // Nulo hasta que se reserva el número N (FE-12).
        builder.Property(cf => cf.NumeroComprobante)
            .HasColumnName("numero_comprobante");

        builder.Property(cf => cf.Estado)
            .HasColumnName("estado")
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(cf => cf.ImporteTotal)
            .HasColumnName("importe_total")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(cf => cf.Cae)
            .HasColumnName("cae")
            .HasMaxLength(ComprobanteFiscal.LongitudCae);

        // Fechas calendario sin hora, tal como las informa ARCA.
        builder.Property(cf => cf.FechaVtoCae)
            .HasColumnName("fecha_vto_cae")
            .HasColumnType("date");

        builder.Property(cf => cf.FechaComprobante)
            .HasColumnName("fecha_comprobante")
            .HasColumnType("date");

        builder.Property(cf => cf.FechaAutorizacion)
            .HasColumnName("fecha_autorizacion");

        builder.Property(cf => cf.MotivoUltimoError)
            .HasColumnName("motivo_ultimo_error")
            .HasMaxLength(ComprobanteFiscal.LongitudMaximaMotivo);

        builder.Property(cf => cf.CantidadIntentos)
            .HasColumnName("cantidad_intentos")
            .IsRequired();

        builder.Property(cf => cf.FechaUltimoIntento)
            .HasColumnName("fecha_ultimo_intento");

        // Foto del receptor al emitir (FE-04): vive en la misma tabla, como tipo propio (owned type). Para el consumidor
        // final anónimo el documento queda nulo.
        builder.OwnsOne(cf => cf.Receptor, receptor =>
        {
            receptor.Property(r => r.TipoDocumento)
                .HasColumnName("receptor_tipo_documento")
                .HasConversion<string>()
                .HasMaxLength(20);

            receptor.Property(r => r.NumeroDocumento)
                .HasColumnName("receptor_numero_documento")
                .HasMaxLength(20);

            receptor.Property(r => r.CondicionIva)
                .HasColumnName("receptor_condicion_iva")
                .HasConversion<string>()
                .HasMaxLength(30)
                .IsRequired();
        });

        builder.Navigation(cf => cf.Receptor).IsRequired();

        builder.Property(cf => cf.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(cf => cf.DeletedAt)
            .HasColumnName("deleted_at");

        // Control de concurrencia optimista: dos terminales (o el reintento por lote y el cajero) no pueden resolver el
        // mismo comprobante a la vez. Shadow property, igual que en Presupuesto y Articulo.
        builder.Property<byte[]>("RowVersion")
            .HasColumnName("row_version")
            .IsRowVersion();

        builder.Ignore(cf => cf.IsDeleted);

        // Un comprobante por venta (FE-16): último cinturón si dos terminales emiten la misma venta a la vez.
        builder.HasIndex(cf => cf.IdVenta)
            .IsUnique()
            .HasFilter("[id_venta] IS NOT NULL")
            .HasDatabaseName("UX_COMPROBANTES_FISCALES_id_venta");

        // Una factura por liquidación (LQ-17).
        builder.HasIndex(cf => cf.IdLiquidacion)
            .IsUnique()
            .HasFilter("[id_liquidacion] IS NOT NULL")
            .HasDatabaseName("UX_COMPROBANTES_FISCALES_id_liquidacion");

        // El talonario (FE-12): ningún par de comprobantes comparte (punto de venta, tipo, número). Quién tiene el
        // número N lo responde la base; los que aún no reservaron número (NULL) no compiten por el índice.
        builder.HasIndex(cf => new { cf.PuntoVenta, cf.TipoComprobante, cf.NumeroComprobante })
            .IsUnique()
            .HasFilter("[numero_comprobante] IS NOT NULL")
            .HasDatabaseName("UX_COMPROBANTES_FISCALES_Talonario");

        // La consola de comprobantes filtra por estado (pendientes, inciertos, rechazados).
        builder.HasIndex(cf => cf.Estado)
            .HasDatabaseName("IX_COMPROBANTES_FISCALES_estado");

        // Referencia por identidad, sin navegación (FE-16): la venta es inmutable y el comprobante evoluciona aparte.
        builder.HasOne<Venta>()
            .WithOne()
            .HasForeignKey<ComprobanteFiscal>(cf => cf.IdVenta)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<LiquidacionCuentaCorriente>()
            .WithOne()
            .HasForeignKey<ComprobanteFiscal>(cf => cf.IdLiquidacion)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
