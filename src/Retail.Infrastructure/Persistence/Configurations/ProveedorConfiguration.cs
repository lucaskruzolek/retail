using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Retail.Domain.Entities;

namespace Retail.Infrastructure.Persistence.Configurations;

public class ProveedorConfiguration : IEntityTypeConfiguration<Proveedor>
{
    public void Configure(EntityTypeBuilder<Proveedor> builder)
    {
        // Defensa en profundidad (Ley 7 de persistencia): aunque el agregado ya normaliza el CUIT, la base rechaza
        // por su cuenta cualquier valor que no sean 11 dígitos, por ejemplo un INSERT manual con guiones. El
        // dígito verificador no se controla acá: sería lógica de negocio en la base, prohibida por la Ley 6.
        builder.ToTable("PROVEEDORES", t =>
        {
            t.HasCheckConstraint("CK_PROVEEDORES_Cuit", "LEN([cuit]) = 11 AND [cuit] NOT LIKE '%[^0-9]%'");
            t.HasCheckConstraint("CK_PROVEEDORES_RecargoFactura", "[recargo_factura_porcentaje] BETWEEN 0 AND 100");
        });

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Id)
            .HasColumnName("id_proveedor");

        builder.Property(p => p.RazonSocial)
            .HasColumnName("razon_social")
            .HasMaxLength(150)
            .IsRequired();

        builder.Property(p => p.Cuit)
            .HasColumnName("cuit")
            .HasMaxLength(20)
            .IsRequired();

        builder.HasIndex(p => p.Cuit)
            .IsUnique()
            .HasFilter("[deleted_at] IS NULL");

        builder.Property(p => p.Telefono)
            .HasColumnName("telefono")
            .HasMaxLength(50);

        builder.Property(p => p.Email)
            .HasColumnName("email")
            .HasMaxLength(100);

        // Recargo porcentual que el proveedor suma al total de sus facturas (0 a 100).
        builder.Property(p => p.RecargoFacturaPorcentaje)
            .HasColumnName("recargo_factura_porcentaje")
            .HasPrecision(5, 2)
            .HasDefaultValue(0m)
            .IsRequired();

        // Preferencia de clasificar el catálogo en cada importación (Track 6.6, M-75).
        builder.Property(p => p.ClasificaCatalogo)
            .HasColumnName("clasifica_catalogo")
            .HasDefaultValue(false)
            .IsRequired();

        // Formato de la última planilla importada (FP-1): objeto de valor opcional en columnas de PROVEEDORES. Las tres
        // columnas obligatorias y la fila de encabezado son IsRequired para que EF distinga "sin formato" (todas NULL)
        // de "con formato"; los nombres opcionales quedan nulables.
        builder.OwnsOne(p => p.FormatoPlanilla, formato =>
        {
            formato.Property(f => f.ColumnaCodigo).HasColumnName("formato_columna_codigo").HasMaxLength(100).IsRequired();
            formato.Property(f => f.ColumnaDescripcion).HasColumnName("formato_columna_descripcion").HasMaxLength(100).IsRequired();
            formato.Property(f => f.ColumnaPrecioCosto).HasColumnName("formato_columna_precio_costo").HasMaxLength(100).IsRequired();
            formato.Property(f => f.ColumnaCodigoBarras).HasColumnName("formato_columna_codigo_barras").HasMaxLength(100);
            formato.Property(f => f.ColumnaRubro).HasColumnName("formato_columna_rubro").HasMaxLength(100);
            formato.Property(f => f.ColumnaCategoria).HasColumnName("formato_columna_categoria").HasMaxLength(100);
            formato.Property(f => f.ColumnaMarca).HasColumnName("formato_columna_marca").HasMaxLength(100);
            formato.Property(f => f.FilaEncabezado).HasColumnName("formato_fila_encabezado").IsRequired();
        });

        builder.Property(p => p.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(p => p.DeletedAt)
            .HasColumnName("deleted_at");

        builder.Ignore(p => p.IsDeleted);

        // Equivalencias de clasificación (Track 6.6, M-13): entidad interna del agregado, escrita a través de la lista
        // privada _equivalencias. Cascade como los hijos de una venta: nunca se ejecuta, el borrado es lógico (Ley 3).
        builder.HasMany(p => p.Equivalencias)
            .WithOne(e => e.Proveedor)
            .HasForeignKey(e => e.IdProveedor)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(p => p.Equivalencias)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
