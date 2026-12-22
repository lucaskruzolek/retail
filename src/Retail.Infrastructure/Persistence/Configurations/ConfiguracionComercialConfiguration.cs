using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Retail.Domain.Entities;
using Retail.Domain.Enums;

namespace Retail.Infrastructure.Persistence.Configurations;

/// <summary>
/// Mapeo de <see cref="ConfiguracionComercial"/> a CONFIGURACION_COMERCIAL (D-38): una única fila, con id fijo
/// (<see cref="ConfiguracionComercial.IdUnico"/>, sin IDENTITY), que siembra la migración como dato de referencia del
/// esquema, igual que los roles.
/// </summary>
public class ConfiguracionComercialConfiguration : IEntityTypeConfiguration<ConfiguracionComercial>
{
    // Fecha fija de la fila sembrada: HasData necesita valores constantes para no generar una migración en cada cambio.
    private static readonly DateTime FechaSiembra = new(2026, 11, 11, 0, 0, 0, DateTimeKind.Utc);

    public void Configure(EntityTypeBuilder<ConfiguracionComercial> builder)
    {
        builder.ToTable("CONFIGURACION_COMERCIAL", tabla =>
        {
            // Defensa en profundidad: solo las políticas que conoce el Dominio (RedondeoPrecioEnum).
            tabla.HasCheckConstraint(
                "CK_CONFIGURACION_COMERCIAL_RedondeoPrecio",
                "[redondeo_precio] IN ('EnteroMasCercano', 'MultiploDe5Superior', 'MultiploDe5Inferior', " +
                "'MultiploDe10Superior', 'MultiploDe10Inferior', 'MultiploDe100Superior', 'MultiploDe100Inferior', " +
                "'MultiploDe50Superior', 'MultiploDe50Inferior')");

            // Misma defensa para la política de facturación (PoliticaFacturacionEnum, VF-02).
            tabla.HasCheckConstraint(
                "CK_CONFIGURACION_COMERCIAL_PoliticaFacturacion",
                "[politica_facturacion] IN ('SiempreFacturar', 'SegunMedioDePago', 'Manual')");

            // Perfil del monotributo (Módulo 5.7): categoría de A a K (MM-26: es el único dato declarado).
            tabla.HasCheckConstraint(
                "CK_CONFIGURACION_COMERCIAL_PerfilMonotributo",
                "[categoria_monotributo] IS NULL OR [categoria_monotributo] BETWEEN 'A' AND 'K'");

            // Markup predeterminado: el mismo rango que valida el Dominio (0 a PorcentajeGananciaMaximo).
            tabla.HasCheckConstraint(
                "CK_CONFIGURACION_COMERCIAL_PorcentajeGananciaPredeterminado",
                "[porcentaje_ganancia_predeterminado] BETWEEN 0 AND 1000");
        });

        builder.HasKey(c => c.Id);

        builder.Property(c => c.Id)
            .HasColumnName("id_configuracion_comercial")
            .ValueGeneratedNever();

        builder.Property(c => c.RedondeoPrecio)
            .HasColumnName("redondeo_precio")
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        // Datos fiscales del emisor (FE-02, FE-03). La fila sembrada queda como Responsable Inscripto con el tope por
        // defecto; el CUIT es nulo hasta que el Gerente lo carga (sin CUIT no se puede facturar).
        builder.Property(c => c.CondicionFiscalEmisor)
            .HasColumnName("condicion_fiscal_emisor")
            .HasConversion<string>()
            .HasMaxLength(30)
            .HasSentinel((CondicionFiscalEmisorEnum)0)
            .HasDefaultValue(CondicionFiscalEmisorEnum.ResponsableInscripto)
            .IsRequired();

        builder.Property(c => c.CuitEmisor)
            .HasColumnName("cuit_emisor")
            .HasMaxLength(11);

        builder.Property(c => c.TopeConsumidorFinalAnonimo)
            .HasColumnName("tope_consumidor_final_anonimo")
            .HasPrecision(18, 2)
            .HasDefaultValue(ConfiguracionComercial.TopeConsumidorFinalAnonimoPorDefecto)
            .IsRequired();

        // Facturación opcional (Módulo 5.5, VF-02): texto, como las otras políticas de esta tabla, y las filas existentes
        // quedan en SiempreFacturar, el valor de fábrica.
        builder.Property(c => c.PoliticaFacturacion)
            .HasColumnName("politica_facturacion")
            .HasConversion<string>()
            .HasMaxLength(30)
            .HasDefaultValue(PoliticaFacturacionEnum.SiempreFacturar)
            .IsRequired();

        // Datos del emisor que lleva la factura en PDF (VF-14). Nulos hasta que el Gerente los carga: no bloquean la
        // emisión (VF-15).
        builder.Property(c => c.RazonSocialEmisor)
            .HasColumnName("razon_social_emisor")
            .HasMaxLength(ConfiguracionComercial.LongitudMaximaRazonSocialEmisor);

        builder.Property(c => c.DomicilioComercialEmisor)
            .HasColumnName("domicilio_comercial_emisor")
            .HasMaxLength(ConfiguracionComercial.LongitudMaximaDomicilioComercialEmisor);

        builder.Property(c => c.IngresosBrutosEmisor)
            .HasColumnName("ingresos_brutos_emisor")
            .HasMaxLength(ConfiguracionComercial.LongitudMaximaIngresosBrutosEmisor);

        builder.Property(c => c.InicioActividadesEmisor)
            .HasColumnName("inicio_actividades_emisor");

        // Perfil del monotributo (Módulo 5.7, MM-06). Nulo hasta que el Gerente lo carga. La letra se guarda como char(1)
        // y el CHECK rechaza lo que no sea una categoría de A a K.
        builder.Property(c => c.CategoriaMonotributoDeclarada)
            .HasColumnName("categoria_monotributo")
            .HasConversion<string>()
            .HasMaxLength(1)
            .IsFixedLength()
            .IsUnicode(false);

        // Markup predeterminado de los formularios de artículos. Las filas existentes quedan en el valor de fábrica (40).
        // El centinela es -1 y no 0: un markup predeterminado de 0 % es válido y EF no debe tomarlo por "sin asignar".
        builder.Property(c => c.PorcentajeGananciaPredeterminado)
            .HasColumnName("porcentaje_ganancia_predeterminado")
            .HasPrecision(18, 4)
            .HasSentinel(-1m)
            .HasDefaultValue(ConfiguracionComercial.PorcentajeGananciaPredeterminadoDeFabrica)
            .IsRequired();

        builder.Property(c => c.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(c => c.DeletedAt)
            .HasColumnName("deleted_at");

        builder.HasData(new
        {
            Id = ConfiguracionComercial.IdUnico,
            RedondeoPrecio = RedondeoPrecioEnum.EnteroMasCercano,
            CondicionFiscalEmisor = CondicionFiscalEmisorEnum.ResponsableInscripto,
            TopeConsumidorFinalAnonimo = ConfiguracionComercial.TopeConsumidorFinalAnonimoPorDefecto,
            PorcentajeGananciaPredeterminado = ConfiguracionComercial.PorcentajeGananciaPredeterminadoDeFabrica,
            CreatedAt = FechaSiembra,
            DeletedAt = (DateTime?)null
        });
    }
}
