using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Retail.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PorcentajeGananciaPredeterminado : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "porcentaje_ganancia_predeterminado",
                table: "CONFIGURACION_COMERCIAL",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 40m);

            migrationBuilder.AlterColumn<decimal>(
                name: "porcentaje_ganancia",
                table: "ARTICULOS",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,2)",
                oldPrecision: 18,
                oldScale: 2);

            migrationBuilder.UpdateData(
                table: "CONFIGURACION_COMERCIAL",
                keyColumn: "id_configuracion_comercial",
                keyValue: 1,
                column: "porcentaje_ganancia_predeterminado",
                value: 40m);

            migrationBuilder.AddCheckConstraint(
                name: "CK_CONFIGURACION_COMERCIAL_PorcentajeGananciaPredeterminado",
                table: "CONFIGURACION_COMERCIAL",
                sql: "[porcentaje_ganancia_predeterminado] BETWEEN 0 AND 1000");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CONFIGURACION_COMERCIAL_PorcentajeGananciaPredeterminado",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.DropColumn(
                name: "porcentaje_ganancia_predeterminado",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.AlterColumn<decimal>(
                name: "porcentaje_ganancia",
                table: "ARTICULOS",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);
        }
    }
}
