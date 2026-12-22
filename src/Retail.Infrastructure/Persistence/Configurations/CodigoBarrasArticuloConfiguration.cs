using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Retail.Domain.Common;
using Retail.Domain.Entities;

namespace Retail.Infrastructure.Persistence.Configurations;

public class CodigoBarrasArticuloConfiguration : IEntityTypeConfiguration<CodigoBarrasArticulo>
{
    public void Configure(EntityTypeBuilder<CodigoBarrasArticulo> builder)
    {
        builder.ToTable("ARTICULOS_CODIGOS_BARRAS");

        builder.HasKey(c => c.Id);

        builder.Property(c => c.Id)
            .HasColumnName("id_codigo_barras");

        builder.Property(c => c.IdArticulo)
            .HasColumnName("id_articulo")
            .IsRequired();

        builder.Property(c => c.Codigo)
            .HasColumnName("codigo")
            .HasMaxLength(ReglasCodigoBarras.LongitudMaximaCodigoArticulo)
            .IsRequired();

        // Filtrado como el del código principal: una baja libera el código (RF-06).
        builder.HasIndex(c => c.Codigo)
            .IsUnique()
            .HasFilter("[deleted_at] IS NULL")
            .HasDatabaseName("IX_ARTICULOS_CODIGOS_BARRAS_codigo");

        builder.Property(c => c.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(c => c.DeletedAt)
            .HasColumnName("deleted_at");

        builder.Ignore(c => c.IsDeleted);

        builder.HasOne<Articulo>()
            .WithMany(a => a.CodigosAdicionales)
            .HasForeignKey(c => c.IdArticulo)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
