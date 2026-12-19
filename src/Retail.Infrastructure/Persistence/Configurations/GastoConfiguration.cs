using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Retail.Domain.Entities;

namespace Retail.Infrastructure.Persistence.Configurations;

public class GastoConfiguration : IEntityTypeConfiguration<Gasto>
{
    public void Configure(EntityTypeBuilder<Gasto> builder)
    {
        builder.ToTable("GASTOS", t =>
        {
            t.HasCheckConstraint("CK_GASTOS_Monto", "[monto] > 0");
            t.HasCheckConstraint("CK_GASTOS_TipoComprobante", "[tipo_comprobante] IN ('FACTURA', 'REMITO')");
        });

        builder.HasKey(g => g.Id);

        builder.Property(g => g.Id)
            .HasColumnName("id_gasto");

        builder.Property(g => g.FechaEmision)
            .HasColumnName("fecha_emision")
            .IsRequired();

        builder.Property(g => g.Monto)
            .HasColumnName("monto")
            .HasPrecision(18, 2)
            .IsRequired();

        // La categoría se guarda como texto legible, igual que el estado del pedido (G-3).
        builder.Property(g => g.Categoria)
            .HasColumnName("categoria")
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(g => g.Descripcion)
            .HasColumnName("descripcion")
            .HasMaxLength(Gasto.LongitudMaximaDescripcion)
            .IsRequired();

        builder.Property(g => g.IdProveedor)
            .HasColumnName("id_proveedor");

        builder.Property(g => g.IdUsuario)
            .HasColumnName("id_usuario")
            .IsRequired();

        builder.Property(g => g.TipoComprobante)
            .HasColumnName("tipo_comprobante")
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(g => g.NumeroComprobante)
            .HasColumnName("numero_comprobante")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(g => g.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(g => g.DeletedAt)
            .HasColumnName("deleted_at");

        builder.Ignore(g => g.IsDeleted);

        builder.HasOne(g => g.Proveedor)
            .WithMany()
            .HasForeignKey(g => g.IdProveedor)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(g => g.Usuario)
            .WithMany()
            .HasForeignKey(g => g.IdUsuario)
            .OnDelete(DeleteBehavior.Restrict);

        // Las consultas del tablero y del monotributo filtran por rango de fecha: el índice evita recorrer la tabla.
        builder.HasIndex(g => g.FechaEmision)
            .HasDatabaseName("IX_GASTOS_FechaEmision");

        // Defensa en profundidad contra cargar dos veces el mismo comprobante de un proveedor. Solo aplica con
        // proveedor y número (un remito puede no tener ninguno) y a los gastos no dados de baja.
        builder.HasIndex(g => new { g.IdProveedor, g.TipoComprobante, g.NumeroComprobante })
            .HasFilter("[id_proveedor] IS NOT NULL AND [numero_comprobante] <> '' AND [deleted_at] IS NULL")
            .IsUnique()
            .HasDatabaseName("UX_GASTOS_Comprobante");
    }
}
