using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Retail.Domain.Entities;

namespace Retail.Infrastructure.Persistence.Configurations;

/// <summary>
/// Mapeo de <see cref="CategoriaMonotributo"/> a CATEGORIAS_MONOTRIBUTO (Módulo 5.7, MM-02): entidad interna de
/// <see cref="EscalaMonotributo"/>, sin repositorio propio.
/// </summary>
public class CategoriaMonotributoConfiguration : IEntityTypeConfiguration<CategoriaMonotributo>
{
    public void Configure(EntityTypeBuilder<CategoriaMonotributo> builder)
    {
        builder.ToTable("CATEGORIAS_MONOTRIBUTO", tabla =>
        {
            tabla.HasCheckConstraint("CK_CATEGORIAS_MONOTRIBUTO_Letra", "[letra] BETWEEN 'A' AND 'K'");
            tabla.HasCheckConstraint(
                "CK_CATEGORIAS_MONOTRIBUTO_Valores",
                "[tope_ingresos] > 0 AND [superficie_m2] > 0 AND [energia_kwh] > 0 AND [alquileres] > 0");
        });

        builder.HasKey(c => c.Id);

        builder.Property(c => c.Id)
            .HasColumnName("id_categoria_monotributo");

        builder.Property(c => c.IdEscala)
            .HasColumnName("id_escala")
            .IsRequired();

        // EF mapea un char a entero por defecto: se guarda como char(1) para que la letra se lea en la base.
        builder.Property(c => c.Letra)
            .HasColumnName("letra")
            .HasConversion<string>()
            .HasMaxLength(1)
            .IsFixedLength()
            .IsUnicode(false)
            .IsRequired();

        builder.Property(c => c.TopeIngresosAnuales)
            .HasColumnName("tope_ingresos")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(c => c.SuperficieMaximaM2)
            .HasColumnName("superficie_m2")
            .HasPrecision(10, 2)
            .IsRequired();

        builder.Property(c => c.EnergiaMaximaKwh)
            .HasColumnName("energia_kwh")
            .HasPrecision(10, 2)
            .IsRequired();

        builder.Property(c => c.AlquileresMaximosAnuales)
            .HasColumnName("alquileres")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(c => c.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(c => c.DeletedAt)
            .HasColumnName("deleted_at");

        builder.Ignore(c => c.IsDeleted);

        // Una letra por escala.
        builder.HasIndex(c => new { c.IdEscala, c.Letra })
            .IsUnique()
            .HasDatabaseName("UX_CATEGORIAS_MONOTRIBUTO_id_escala_letra");

        builder.HasOne(c => c.Escala)
            .WithMany(e => e.Categorias)
            .HasForeignKey(c => c.IdEscala)
            // Ley 3: no hay borrado físico. La cascada es solo la regla del motor: una escala se da de baja de forma
            // lógica y sus categorías no se quitan.
            .OnDelete(DeleteBehavior.Cascade);
    }
}
