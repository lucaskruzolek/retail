using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Retail.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RecargoFacturaYDocumentoOpcional : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CLIENTES_numero_documento",
                table: "CLIENTES");

            migrationBuilder.AddColumn<decimal>(
                name: "recargo_factura_porcentaje",
                table: "PROVEEDORES",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "recargo_monto",
                table: "COMPRAS",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "recargo_porcentaje",
                table: "COMPRAS",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AlterColumn<string>(
                name: "tipo_documento",
                table: "CLIENTES",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20);

            migrationBuilder.AlterColumn<string>(
                name: "numero_documento",
                table: "CLIENTES",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20);

            migrationBuilder.AddCheckConstraint(
                name: "CK_PROVEEDORES_RecargoFactura",
                table: "PROVEEDORES",
                sql: "[recargo_factura_porcentaje] BETWEEN 0 AND 100");

            migrationBuilder.AddCheckConstraint(
                name: "CK_COMPRAS_Recargo",
                table: "COMPRAS",
                sql: "[recargo_porcentaje] BETWEEN 0 AND 100 AND [recargo_monto] >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_CLIENTES_numero_documento",
                table: "CLIENTES",
                column: "numero_documento",
                unique: true,
                filter: "[deleted_at] IS NULL AND [numero_documento] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PROVEEDORES_RecargoFactura",
                table: "PROVEEDORES");

            migrationBuilder.DropCheckConstraint(
                name: "CK_COMPRAS_Recargo",
                table: "COMPRAS");

            migrationBuilder.DropIndex(
                name: "IX_CLIENTES_numero_documento",
                table: "CLIENTES");

            migrationBuilder.DropColumn(
                name: "recargo_factura_porcentaje",
                table: "PROVEEDORES");

            migrationBuilder.DropColumn(
                name: "recargo_monto",
                table: "COMPRAS");

            migrationBuilder.DropColumn(
                name: "recargo_porcentaje",
                table: "COMPRAS");

            migrationBuilder.AlterColumn<string>(
                name: "tipo_documento",
                table: "CLIENTES",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "numero_documento",
                table: "CLIENTES",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CLIENTES_numero_documento",
                table: "CLIENTES",
                column: "numero_documento",
                unique: true,
                filter: "[deleted_at] IS NULL");
        }
    }
}
