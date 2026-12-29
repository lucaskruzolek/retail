using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Retail.Domain.Entities;

namespace Retail.Infrastructure.Persistence.Configurations;

/// <summary>Mapeo de <see cref="RenglonLiquidacion"/> a LIQUIDACIONES_CC_RENGLONES (RF-39).</summary>
public class RenglonLiquidacionConfiguration : IEntityTypeConfiguration<RenglonLiquidacion>
{
    public void Configure(EntityTypeBuilder<RenglonLiquidacion> builder)
    {
        builder.ToTable("LIQUIDACIONES_CC_RENGLONES", t =>
        {
            t.HasCheckConstraint(
                "CK_LIQUIDACIONES_CC_RENGLONES_Valores",
                "[cantidad] > 0 AND [precio_original] >= 0 AND [precio_aplicado] >= 0 AND [bonificacion] >= 0 AND [importe] >= 0");
        });

        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).HasColumnName("id_renglon_liquidacion");
        builder.Property(r => r.IdLiquidacion).HasColumnName("id_liquidacion").IsRequired();
        builder.Property(r => r.IdVenta).HasColumnName("id_venta").IsRequired();
        builder.Property(r => r.IdArticulo).HasColumnName("id_articulo").IsRequired();
        builder.Property(r => r.Descripcion)
            .HasColumnName("descripcion")
            .HasMaxLength(RenglonLiquidacion.LongitudMaximaDescripcion)
            .IsRequired();
        builder.Property(r => r.Cantidad).HasColumnName("cantidad").IsRequired();
        builder.Property(r => r.PrecioOriginal).HasColumnName("precio_original").HasPrecision(18, 2).IsRequired();
        builder.Property(r => r.PrecioAplicado).HasColumnName("precio_aplicado").HasPrecision(18, 2).IsRequired();
        builder.Property(r => r.Bonificacion).HasColumnName("bonificacion").HasPrecision(18, 2).IsRequired();
        builder.Property(r => r.Importe).HasColumnName("importe").HasPrecision(18, 2).IsRequired();
        builder.Property(r => r.TratamientoIva)
            .HasColumnName("tratamiento_iva")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(r => r.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(r => r.DeletedAt).HasColumnName("deleted_at");
        builder.Ignore(r => r.IsDeleted);

        builder.HasOne<Venta>().WithMany().HasForeignKey(r => r.IdVenta).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Articulo>().WithMany().HasForeignKey(r => r.IdArticulo).OnDelete(DeleteBehavior.Restrict);
    }
}
