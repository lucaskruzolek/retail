using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Retail.Domain.Entities;

namespace Retail.Infrastructure.Persistence.Configurations;

/// <summary>Mapeo de <see cref="VentaLiquidada"/> a LIQUIDACIONES_CC_VENTAS (RF-39).</summary>
public class VentaLiquidadaConfiguration : IEntityTypeConfiguration<VentaLiquidada>
{
    public void Configure(EntityTypeBuilder<VentaLiquidada> builder)
    {
        builder.ToTable("LIQUIDACIONES_CC_VENTAS", t =>
        {
            t.HasCheckConstraint("CK_LIQUIDACIONES_CC_VENTAS_Importes", "[importe_original] >= 0 AND [importe_liquidado] >= 0");
        });

        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).HasColumnName("id_venta_liquidada");
        builder.Property(v => v.IdLiquidacion).HasColumnName("id_liquidacion").IsRequired();
        builder.Property(v => v.IdVenta).HasColumnName("id_venta").IsRequired();
        builder.Property(v => v.SoloCobro).HasColumnName("solo_cobro").IsRequired();
        builder.Property(v => v.ImporteOriginal).HasColumnName("importe_original").HasPrecision(18, 2).IsRequired();
        builder.Property(v => v.ImporteLiquidado).HasColumnName("importe_liquidado").HasPrecision(18, 2).IsRequired();
        builder.Property(v => v.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(v => v.DeletedAt).HasColumnName("deleted_at");
        builder.Ignore(v => v.IsDeleted);

        // Una venta se liquida una sola vez (LQ-03): última barrera si dos terminales la liquidan a la vez.
        builder.HasIndex(v => v.IdVenta).IsUnique().HasDatabaseName("UX_LIQUIDACIONES_CC_VENTAS_id_venta");

        builder.HasOne<Venta>().WithMany().HasForeignKey(v => v.IdVenta).OnDelete(DeleteBehavior.Restrict);
    }
}
