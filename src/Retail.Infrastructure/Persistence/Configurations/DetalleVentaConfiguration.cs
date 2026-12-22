using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Retail.Domain.Entities;
using Retail.Domain.Enums;

namespace Retail.Infrastructure.Persistence.Configurations;

public class DetalleVentaConfiguration : IEntityTypeConfiguration<DetalleVenta>
{
    public void Configure(EntityTypeBuilder<DetalleVenta> builder)
    {
        builder.ToTable("DETALLE_VENTAS", t =>
        {
            t.HasCheckConstraint("CK_DETALLE_VENTAS_Valores", "[cantidad] > 0 AND [precio_unitario] >= 0 AND [costo_unitario] >= 0 AND [subtotal_item] >= 0");
            t.HasCheckConstraint("CK_DETALLE_VENTAS_Descuento", CheckDescuento.Sql);
            t.HasCheckConstraint("CK_DETALLE_VENTAS_ImporteDescuento", "[monto_descuento] >= 0");
        });

        builder.HasKey(dv => dv.Id);

        builder.Property(dv => dv.Id)
            .HasColumnName("id_detalle");

        builder.Property(dv => dv.IdVenta)
            .HasColumnName("id_venta")
            .IsRequired();

        builder.Property(dv => dv.IdArticulo)
            .HasColumnName("id_articulo")
            .IsRequired();

        builder.Property(dv => dv.Cantidad)
            .HasColumnName("cantidad")
            .IsRequired();

        builder.Property(dv => dv.PrecioUnitario)
            .HasColumnName("precio_unitario")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(dv => dv.CostoUnitario)
            .HasColumnName("costo_unitario")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(dv => dv.TipoDescuento)
            .HasColumnName("tipo_descuento")
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(dv => dv.ValorDescuento)
            .HasColumnName("valor_descuento")
            .HasPrecision(18, 2);

        builder.Ignore(dv => dv.DescuentoComercial);

        builder.Property(dv => dv.MontoDescuento)
            .HasColumnName("monto_descuento")
            .HasPrecision(18, 2)
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(dv => dv.SubtotalItem)
            .HasColumnName("subtotal_item")
            .HasPrecision(18, 2)
            .IsRequired();

        // Foto del tratamiento de IVA del artículo al momento de la venta (FE-07), igual que el precio y el costo
        // (RF-25). Las filas anteriores a la migración FacturacionElectronica quedan en Gravado21 (FE-29).
        builder.Property(dv => dv.TratamientoIva)
            .HasColumnName("tratamiento_iva")
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasSentinel((TratamientoIvaEnum)0)
            .HasDefaultValue(TratamientoIvaEnum.Gravado21)
            .IsRequired();

        builder.Property(dv => dv.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(dv => dv.DeletedAt)
            .HasColumnName("deleted_at");

        builder.Ignore(dv => dv.IsDeleted);

        builder.HasOne(dv => dv.Venta)
            .WithMany(v => v.Detalles)
            .HasForeignKey(dv => dv.IdVenta)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(dv => dv.Articulo)
            .WithMany(a => a.DetallesVentas)
            .HasForeignKey(dv => dv.IdArticulo)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
