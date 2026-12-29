using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Retail.Domain.Entities;

namespace Retail.Infrastructure.Persistence.Configurations;

public class VentaConfiguration : IEntityTypeConfiguration<Venta>
{
    public void Configure(EntityTypeBuilder<Venta> builder)
    {
        builder.ToTable("VENTAS", t =>
        {
            t.HasCheckConstraint("CK_VENTAS_Totales", "[subtotal] >= 0 AND [descuento] >= 0 AND [total] >= 0");
            t.HasCheckConstraint("CK_VENTAS_Descuento", CheckDescuento.Sql);
            t.HasCheckConstraint("CK_VENTAS_ImporteDescuento", "[descuento_items] >= 0");
        });

        builder.HasKey(v => v.Id);

        builder.Property(v => v.Id)
            .HasColumnName("id_venta");

        builder.Property(v => v.IdTurno)
            .HasColumnName("id_turno")
            .IsRequired();

        builder.Property(v => v.IdUsuario)
            .HasColumnName("id_usuario")
            .IsRequired();

        // NULL representa al Consumidor Final (D-10): no hace falta una fila "cliente genérico" en CLIENTES.
        builder.Property(v => v.IdCliente)
            .HasColumnName("id_cliente");

        builder.Property(v => v.IdPresupuestoOrigen)
            .HasColumnName("id_presupuesto_origen");

        builder.Property(v => v.IdListaOrigen)
            .HasColumnName("id_lista_origen");

        builder.Property(v => v.FechaHora)
            .HasColumnName("fecha_hora")
            .IsRequired();

        builder.Property(v => v.Subtotal)
            .HasColumnName("subtotal")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(v => v.Descuento)
            .HasColumnName("descuento")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(v => v.TipoDescuento)
            .HasColumnName("tipo_descuento")
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(v => v.ValorDescuento)
            .HasColumnName("valor_descuento")
            .HasPrecision(18, 2);

        builder.Ignore(v => v.DescuentoComercial);

        builder.Property(v => v.DescuentoItems)
            .HasColumnName("descuento_items")
            .HasPrecision(18, 2)
            .HasDefaultValue(0m)
            .IsRequired();

        builder.Property(v => v.Total)
            .HasColumnName("total")
            .HasPrecision(18, 2)
            .IsRequired();

        // RF-39: NULL mientras la parte de cuenta corriente siga pendiente (o si la venta no la tiene).
        builder.Property(v => v.CuentaCorrienteCanceladaEn)
            .HasColumnName("cuenta_corriente_cancelada_en");

        builder.Property(v => v.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(v => v.DeletedAt)
            .HasColumnName("deleted_at");

        builder.Ignore(v => v.IsDeleted);

        // RNF-09: todos los reportes filtran las ventas por rango de fecha. El filtro del índice coincide con el de la
        // consulta (baja lógica) y las columnas incluidas cubren los totales y la agrupación por cajero sin leer la tabla.
        builder.HasIndex(v => v.FechaHora)
            .HasDatabaseName("IX_VENTAS_fecha_hora")
            .HasFilter("[deleted_at] IS NULL")
            .IncludeProperties(v => new { v.Subtotal, v.Descuento, v.DescuentoItems, v.Total, v.IdUsuario });

        builder.HasOne(v => v.TurnoCaja)
            .WithMany(tc => tc.Ventas)
            .HasForeignKey(v => v.IdTurno)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(v => v.Usuario)
            .WithMany(u => u.Ventas)
            .HasForeignKey(v => v.IdUsuario)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(v => v.Cliente)
            .WithMany(c => c.Ventas)
            .HasForeignKey(v => v.IdCliente)
            .OnDelete(DeleteBehavior.Restrict);

        // PS-13: un presupuesto genera como máximo una venta. Es la última barrera si dos terminales lo convierten a la
        // vez y el rowversion no alcanzara; las ventas sin presupuesto (NULL) no compiten por el índice.
        builder.HasIndex(v => v.IdPresupuestoOrigen)
            .IsUnique()
            .HasFilter("[id_presupuesto_origen] IS NOT NULL")
            .HasDatabaseName("IX_VENTAS_IdPresupuestoOrigen");

        builder.HasOne(v => v.PresupuestoOrigen)
            .WithMany()
            .HasForeignKey(v => v.IdPresupuestoOrigen)
            .OnDelete(DeleteBehavior.Restrict);

        // L-09: una lista se vende ilimitadas veces, por eso el índice NO es único (a diferencia del presupuesto).
        // Sirve para contar las ventas de cada lista en la grilla.
        builder.HasIndex(v => v.IdListaOrigen)
            .HasDatabaseName("IX_VENTAS_id_lista_origen");

        builder.HasOne(v => v.ListaOrigen)
            .WithMany()
            .HasForeignKey(v => v.IdListaOrigen)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
