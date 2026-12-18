using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Retail.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// MM-26: el monitor del monotributo deja de evaluar la superficie, la energía y los alquileres. Se quitan los tres
    /// valores declarados del perfil (CONFIGURACION_COMERCIAL) y los tres máximos de cada categoría
    /// (CATEGORIAS_MONOTRIBUTO). Los CHECK se reemplazan ANTES de borrar las columnas, porque las nombran.
    /// </summary>
    public partial class QuitarParametrosFisicosMonotributo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CONFIGURACION_COMERCIAL_PerfilMonotributo",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CATEGORIAS_MONOTRIBUTO_Valores",
                table: "CATEGORIAS_MONOTRIBUTO");

            migrationBuilder.DropColumn(
                name: "alquileres_anuales",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.DropColumn(
                name: "energia_kwh",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.DropColumn(
                name: "superficie_m2",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.DropColumn(
                name: "alquileres",
                table: "CATEGORIAS_MONOTRIBUTO");

            migrationBuilder.DropColumn(
                name: "energia_kwh",
                table: "CATEGORIAS_MONOTRIBUTO");

            migrationBuilder.DropColumn(
                name: "superficie_m2",
                table: "CATEGORIAS_MONOTRIBUTO");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CONFIGURACION_COMERCIAL_PerfilMonotributo",
                table: "CONFIGURACION_COMERCIAL",
                sql: "[categoria_monotributo] IS NULL OR [categoria_monotributo] BETWEEN 'A' AND 'K'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CATEGORIAS_MONOTRIBUTO_Valores",
                table: "CATEGORIAS_MONOTRIBUTO",
                sql: "[tope_ingresos] > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CONFIGURACION_COMERCIAL_PerfilMonotributo",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CATEGORIAS_MONOTRIBUTO_Valores",
                table: "CATEGORIAS_MONOTRIBUTO");

            migrationBuilder.AddColumn<decimal>(
                name: "alquileres_anuales",
                table: "CONFIGURACION_COMERCIAL",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "energia_kwh",
                table: "CONFIGURACION_COMERCIAL",
                type: "decimal(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "superficie_m2",
                table: "CONFIGURACION_COMERCIAL",
                type: "decimal(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            // Los valores borrados no se pueden recuperar. Las columnas vuelven con 1 (el mínimo que acepta el CHECK
            // anterior, que exige valores positivos): después de revertir hay que volver a cargar la escala.
            migrationBuilder.AddColumn<decimal>(
                name: "alquileres",
                table: "CATEGORIAS_MONOTRIBUTO",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<decimal>(
                name: "energia_kwh",
                table: "CATEGORIAS_MONOTRIBUTO",
                type: "decimal(10,2)",
                precision: 10,
                scale: 2,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<decimal>(
                name: "superficie_m2",
                table: "CATEGORIAS_MONOTRIBUTO",
                type: "decimal(10,2)",
                precision: 10,
                scale: 2,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddCheckConstraint(
                name: "CK_CONFIGURACION_COMERCIAL_PerfilMonotributo",
                table: "CONFIGURACION_COMERCIAL",
                sql: "([categoria_monotributo] IS NULL OR [categoria_monotributo] BETWEEN 'A' AND 'K') AND ([superficie_m2] IS NULL OR [superficie_m2] >= 0) AND ([energia_kwh] IS NULL OR [energia_kwh] >= 0) AND ([alquileres_anuales] IS NULL OR [alquileres_anuales] >= 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CATEGORIAS_MONOTRIBUTO_Valores",
                table: "CATEGORIAS_MONOTRIBUTO",
                sql: "[tope_ingresos] > 0 AND [superficie_m2] > 0 AND [energia_kwh] > 0 AND [alquileres] > 0");
        }
    }
}
