using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
#pragma warning disable CA1861

namespace Retail.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MonitorMonotributo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "alquileres_anuales",
                table: "CONFIGURACION_COMERCIAL",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "categoria_monotributo",
                table: "CONFIGURACION_COMERCIAL",
                type: "char(1)",
                unicode: false,
                fixedLength: true,
                maxLength: 1,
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

            migrationBuilder.CreateTable(
                name: "ESCALAS_MONOTRIBUTO",
                columns: table => new
                {
                    id_escala_monotributo = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    vigente_desde = table.Column<DateOnly>(type: "date", nullable: false),
                    fuente = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    precio_unitario_maximo = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    porcentaje_compras_exclusion = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2", nullable: false),
                    deleted_at = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ESCALAS_MONOTRIBUTO", x => x.id_escala_monotributo);
                    table.CheckConstraint("CK_ESCALAS_MONOTRIBUTO_Valores", "[precio_unitario_maximo] > 0 AND ([porcentaje_compras_exclusion] IS NULL OR ([porcentaje_compras_exclusion] >= 1 AND [porcentaje_compras_exclusion] <= 100))");
                });

            migrationBuilder.CreateTable(
                name: "CATEGORIAS_MONOTRIBUTO",
                columns: table => new
                {
                    id_categoria_monotributo = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    id_escala = table.Column<int>(type: "int", nullable: false),
                    letra = table.Column<string>(type: "char(1)", unicode: false, fixedLength: true, maxLength: 1, nullable: false),
                    tope_ingresos = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    superficie_m2 = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    energia_kwh = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    alquileres = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime2", nullable: false),
                    deleted_at = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CATEGORIAS_MONOTRIBUTO", x => x.id_categoria_monotributo);
                    table.CheckConstraint("CK_CATEGORIAS_MONOTRIBUTO_Letra", "[letra] BETWEEN 'A' AND 'K'");
                    table.CheckConstraint("CK_CATEGORIAS_MONOTRIBUTO_Valores", "[tope_ingresos] > 0 AND [superficie_m2] > 0 AND [energia_kwh] > 0 AND [alquileres] > 0");
                    table.ForeignKey(
                        name: "FK_CATEGORIAS_MONOTRIBUTO_ESCALAS_MONOTRIBUTO_id_escala",
                        column: x => x.id_escala,
                        principalTable: "ESCALAS_MONOTRIBUTO",
                        principalColumn: "id_escala_monotributo",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.UpdateData(
                table: "CONFIGURACION_COMERCIAL",
                keyColumn: "id_configuracion_comercial",
                keyValue: 1,
                columns: new[] { "alquileres_anuales", "categoria_monotributo", "energia_kwh", "superficie_m2" },
                values: new object[] { null, null, null, null });

            migrationBuilder.AddCheckConstraint(
                name: "CK_CONFIGURACION_COMERCIAL_PerfilMonotributo",
                table: "CONFIGURACION_COMERCIAL",
                sql: "([categoria_monotributo] IS NULL OR [categoria_monotributo] BETWEEN 'A' AND 'K') AND ([superficie_m2] IS NULL OR [superficie_m2] >= 0) AND ([energia_kwh] IS NULL OR [energia_kwh] >= 0) AND ([alquileres_anuales] IS NULL OR [alquileres_anuales] >= 0)");

            migrationBuilder.CreateIndex(
                name: "UX_CATEGORIAS_MONOTRIBUTO_id_escala_letra",
                table: "CATEGORIAS_MONOTRIBUTO",
                columns: new[] { "id_escala", "letra" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_ESCALAS_MONOTRIBUTO_vigente_desde",
                table: "ESCALAS_MONOTRIBUTO",
                column: "vigente_desde",
                unique: true,
                filter: "[deleted_at] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CATEGORIAS_MONOTRIBUTO");

            migrationBuilder.DropTable(
                name: "ESCALAS_MONOTRIBUTO");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CONFIGURACION_COMERCIAL_PerfilMonotributo",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.DropColumn(
                name: "alquileres_anuales",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.DropColumn(
                name: "categoria_monotributo",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.DropColumn(
                name: "energia_kwh",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.DropColumn(
                name: "superficie_m2",
                table: "CONFIGURACION_COMERCIAL");
        }
    }
}
