using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Retail.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormatoPlanillaProveedor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "formato_columna_categoria",
                table: "PROVEEDORES",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "formato_columna_codigo",
                table: "PROVEEDORES",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "formato_columna_codigo_barras",
                table: "PROVEEDORES",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "formato_columna_descripcion",
                table: "PROVEEDORES",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "formato_columna_marca",
                table: "PROVEEDORES",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "formato_columna_precio_costo",
                table: "PROVEEDORES",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "formato_columna_rubro",
                table: "PROVEEDORES",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "formato_fila_encabezado",
                table: "PROVEEDORES",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "formato_columna_categoria",
                table: "PROVEEDORES");

            migrationBuilder.DropColumn(
                name: "formato_columna_codigo",
                table: "PROVEEDORES");

            migrationBuilder.DropColumn(
                name: "formato_columna_codigo_barras",
                table: "PROVEEDORES");

            migrationBuilder.DropColumn(
                name: "formato_columna_descripcion",
                table: "PROVEEDORES");

            migrationBuilder.DropColumn(
                name: "formato_columna_marca",
                table: "PROVEEDORES");

            migrationBuilder.DropColumn(
                name: "formato_columna_precio_costo",
                table: "PROVEEDORES");

            migrationBuilder.DropColumn(
                name: "formato_columna_rubro",
                table: "PROVEEDORES");

            migrationBuilder.DropColumn(
                name: "formato_fila_encabezado",
                table: "PROVEEDORES");
        }
    }
}
