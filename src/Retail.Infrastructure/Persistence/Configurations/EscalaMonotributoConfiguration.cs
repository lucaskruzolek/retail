using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Retail.Domain.Entities;

namespace Retail.Infrastructure.Persistence.Configurations;

/// <summary>
/// Mapeo de <see cref="EscalaMonotributo"/> a ESCALAS_MONOTRIBUTO (Módulo 5.7, MM-02, MM-04). Cada actualización de
/// ARCA es una fila nueva con su fecha de vigencia: no hay dos escalas activas que rijan desde el mismo día.
/// </summary>
public class EscalaMonotributoConfiguration : IEntityTypeConfiguration<EscalaMonotributo>
{
    public void Configure(EntityTypeBuilder<EscalaMonotributo> builder)
    {
        builder.ToTable("ESCALAS_MONOTRIBUTO", tabla =>
        {
            // Defensa en profundidad de la invariante del Dominio.
            tabla.HasCheckConstraint(
                "CK_ESCALAS_MONOTRIBUTO_Valores",
                "[precio_unitario_maximo] > 0 AND ([porcentaje_compras_exclusion] IS NULL " +
                "OR ([porcentaje_compras_exclusion] >= 1 AND [porcentaje_compras_exclusion] <= 100))");
        });

        builder.HasKey(e => e.Id);

        builder.Property(e => e.Id)
            .HasColumnName("id_escala_monotributo");

        builder.Property(e => e.VigenteDesde)
            .HasColumnName("vigente_desde")
            .HasColumnType("date")
            .IsRequired();

        // Única entre las activas (MM-04): una escala dada de baja libera su fecha.
        builder.HasIndex(e => e.VigenteDesde)
            .IsUnique()
            .HasFilter("[deleted_at] IS NULL")
            .HasDatabaseName("UX_ESCALAS_MONOTRIBUTO_vigente_desde");

        builder.Property(e => e.Fuente)
            .HasColumnName("fuente")
            .HasMaxLength(EscalaMonotributo.LongitudMaximaFuente)
            .IsRequired();

        builder.Property(e => e.PrecioUnitarioMaximo)
            .HasColumnName("precio_unitario_maximo")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(e => e.PorcentajeComprasExclusion)
            .HasColumnName("porcentaje_compras_exclusion")
            .HasPrecision(5, 2);

        builder.Property(e => e.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(e => e.DeletedAt)
            .HasColumnName("deleted_at");

        builder.Ignore(e => e.IsDeleted);
        builder.Ignore(e => e.CategoriaMaxima);

        // Las categorías viven dentro de la raíz: EF las puebla por el campo privado, no por la vista de solo lectura.
        builder.Navigation(e => e.Categorias)
            .HasField("_categorias")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
