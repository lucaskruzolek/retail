using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Retail.Domain.Entities;

namespace Retail.Infrastructure.Persistence.Configurations;

/// <summary>
/// Mapeo de <see cref="RegistroActualizacion"/> a REGISTROS_ACTUALIZACION (Track 6.8, AU-10).
/// </summary>
/// <remarks>
/// Sin clave foránea a USUARIOS: quien aprobó es una foto (id + nombre), igual que en REGISTROS_BACKUP, para que la
/// auditoría sobreviva a un cambio de cuenta o a una base restaurada desde una copia anterior.
/// </remarks>
public class RegistroActualizacionConfiguration : IEntityTypeConfiguration<RegistroActualizacion>
{
    public void Configure(EntityTypeBuilder<RegistroActualizacion> builder)
    {
        builder.ToTable("REGISTROS_ACTUALIZACION", tabla =>
        {
            // Defensa en profundidad de las invariantes del agregado.
            tabla.HasCheckConstraint(
                "CK_REGISTROS_ACTUALIZACION_Estado",
                "[estado] IN ('Aprobada', 'Aplicada', 'Fallida', 'Cancelada')");

            // Una actualización solo tiene fecha de fin cuando salió de Aprobada (aplicada, fallida o cancelada).
            tabla.HasCheckConstraint(
                "CK_REGISTROS_ACTUALIZACION_FechaFin",
                "([estado] = 'Aprobada' AND [fecha_fin_utc] IS NULL) OR ([estado] <> 'Aprobada' AND [fecha_fin_utc] IS NOT NULL)");
        });

        builder.HasKey(r => r.Id);

        builder.Property(r => r.Id)
            .HasColumnName("id_registro_actualizacion");

        builder.Property(r => r.Version)
            .HasColumnName("version")
            .HasMaxLength(RegistroActualizacion.LongitudMaximaVersion)
            .IsRequired();

        builder.Property(r => r.Estado)
            .HasColumnName("estado")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        // El agente busca la aprobación pendiente de una versión y la pantalla lista las aprobadas.
        builder.HasIndex(r => r.Estado);

        builder.Property(r => r.FechaProgramadaUtc)
            .HasColumnName("fecha_programada_utc")
            .IsRequired();

        builder.Property(r => r.IdUsuarioAprobo)
            .HasColumnName("id_usuario_aprobo");

        builder.Property(r => r.NombreUsuarioAprobo)
            .HasColumnName("nombre_usuario_aprobo")
            .HasMaxLength(RegistroActualizacion.LongitudMaximaNombreUsuario)
            .IsRequired();

        builder.Property(r => r.FechaAprobacionUtc)
            .HasColumnName("fecha_aprobacion_utc")
            .IsRequired();

        // El historial se lista del más reciente al más antiguo.
        builder.HasIndex(r => r.FechaAprobacionUtc)
            .IsDescending();

        builder.Property(r => r.FechaFinUtc)
            .HasColumnName("fecha_fin_utc");

        builder.Property(r => r.VersionAnterior)
            .HasColumnName("version_anterior")
            .HasMaxLength(RegistroActualizacion.LongitudMaximaVersion);

        builder.Property(r => r.Detalle)
            .HasColumnName("detalle")
            .HasMaxLength(RegistroActualizacion.LongitudMaximaDetalle);

        builder.Property(r => r.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(r => r.DeletedAt)
            .HasColumnName("deleted_at");

        builder.Ignore(r => r.IsDeleted);
    }
}
