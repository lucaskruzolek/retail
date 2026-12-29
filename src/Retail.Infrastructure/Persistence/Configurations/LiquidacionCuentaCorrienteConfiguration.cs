using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Retail.Domain.Entities;

namespace Retail.Infrastructure.Persistence.Configurations;

/// <summary>Mapeo de <see cref="LiquidacionCuentaCorriente"/> a LIQUIDACIONES_CC (Módulo 5.10, RF-39).</summary>
public class LiquidacionCuentaCorrienteConfiguration : IEntityTypeConfiguration<LiquidacionCuentaCorriente>
{
    public void Configure(EntityTypeBuilder<LiquidacionCuentaCorriente> builder)
    {
        builder.ToTable("LIQUIDACIONES_CC", t =>
        {
            t.HasCheckConstraint(
                "CK_LIQUIDACIONES_CC_Importes",
                "[total_original] >= 0 AND [total] >= 0 AND [total_facturable] BETWEEN 0 AND [total] AND [a_cuenta_aplicado] BETWEEN 0 AND [total]");
            t.HasCheckConstraint(
                "CK_LIQUIDACIONES_CC_ModoPrecio",
                "[modo_precio] <> 'Original' OR [total] = [total_original]");
        });

        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).HasColumnName("id_liquidacion");
        builder.Property(l => l.IdCliente).HasColumnName("id_cliente").IsRequired();
        builder.Property(l => l.IdTurno).HasColumnName("id_turno").IsRequired();
        builder.Property(l => l.IdUsuario).HasColumnName("id_usuario").IsRequired();
        builder.Property(l => l.IdCobranza).HasColumnName("id_cobranza");
        builder.Property(l => l.FechaHora).HasColumnName("fecha_hora").IsRequired();
        builder.Property(l => l.ModoPrecio).HasColumnName("modo_precio").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(l => l.TotalOriginal).HasColumnName("total_original").HasPrecision(18, 2).IsRequired();
        builder.Property(l => l.Total).HasColumnName("total").HasPrecision(18, 2).IsRequired();
        builder.Property(l => l.TotalFacturable).HasColumnName("total_facturable").HasPrecision(18, 2).IsRequired();
        builder.Property(l => l.ACuentaAplicado).HasColumnName("a_cuenta_aplicado").HasPrecision(18, 2).IsRequired();
        builder.Property(l => l.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(l => l.DeletedAt).HasColumnName("deleted_at");

        builder.Ignore(l => l.IsDeleted);
        builder.Ignore(l => l.Ajuste);
        builder.Ignore(l => l.ImporteACobrar);

        // El tablero suma los ajustes por rango de fecha.
        builder.HasIndex(l => l.FechaHora).HasDatabaseName("IX_LIQUIDACIONES_CC_fecha_hora");

        builder.HasOne<Cliente>().WithMany().HasForeignKey(l => l.IdCliente).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TurnoCaja>().WithMany().HasForeignKey(l => l.IdTurno).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Usuario>().WithMany().HasForeignKey(l => l.IdUsuario).OnDelete(DeleteBehavior.Restrict);

        // La navegación permite guardar la cobranza y la liquidación juntas: EF Core completa el identificador.
        builder.HasOne(l => l.Cobranza)
            .WithOne()
            .HasForeignKey<LiquidacionCuentaCorriente>(l => l.IdCobranza)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(l => l.Ventas).WithOne().HasForeignKey(v => v.IdLiquidacion).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(l => l.Renglones).WithOne().HasForeignKey(r => r.IdLiquidacion).OnDelete(DeleteBehavior.Cascade);
    }
}
