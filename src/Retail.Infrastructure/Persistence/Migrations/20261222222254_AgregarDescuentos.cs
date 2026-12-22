#pragma warning disable CA1861
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Retail.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AgregarDescuentos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_VENTAS_fecha_hora",
                table: "VENTAS");

            migrationBuilder.AddColumn<decimal>(
                name: "descuento_items",
                table: "VENTAS",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "tipo_descuento",
                table: "VENTAS",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "valor_descuento",
                table: "VENTAS",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tipo_descuento",
                table: "RENGLONES_LISTA",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "valor_descuento",
                table: "RENGLONES_LISTA",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "descuento_items",
                table: "PRESUPUESTOS",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "tipo_descuento",
                table: "PRESUPUESTOS",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "valor_descuento",
                table: "PRESUPUESTOS",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tipo_descuento",
                table: "LISTAS_ARTICULOS",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "valor_descuento",
                table: "LISTAS_ARTICULOS",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "monto_descuento",
                table: "DETALLE_VENTAS",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "tipo_descuento",
                table: "DETALLE_VENTAS",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "valor_descuento",
                table: "DETALLE_VENTAS",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "monto_descuento",
                table: "DETALLE_PRESUPUESTOS",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "tipo_descuento",
                table: "DETALLE_PRESUPUESTOS",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "valor_descuento",
                table: "DETALLE_PRESUPUESTOS",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_VENTAS_fecha_hora",
                table: "VENTAS",
                column: "fecha_hora",
                filter: "[deleted_at] IS NULL")
                .Annotation("SqlServer:Include", new[] { "subtotal", "descuento", "descuento_items", "total", "id_usuario" });

            // Los descuentos generales ya guardados eran importes en pesos: pasan a ser de tipo Monto (DC-09). Va antes
            // de crear los CHECK para que las filas existentes los cumplan.
            migrationBuilder.Sql(
                "UPDATE [VENTAS] SET [tipo_descuento] = N'Monto', [valor_descuento] = [descuento] WHERE [descuento] > 0;");
            migrationBuilder.Sql(
                "UPDATE [PRESUPUESTOS] SET [tipo_descuento] = N'Monto', [valor_descuento] = [descuento] WHERE [descuento] > 0;");

            migrationBuilder.AddCheckConstraint(
                name: "CK_VENTAS_Descuento",
                table: "VENTAS",
                sql: "([tipo_descuento] IS NULL AND [valor_descuento] IS NULL) OR ([tipo_descuento] IS NOT NULL AND [valor_descuento] IS NOT NULL AND [valor_descuento] > 0 AND ([tipo_descuento] = 'Monto' OR ([tipo_descuento] = 'Porcentaje' AND [valor_descuento] <= 100)))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_VENTAS_ImporteDescuento",
                table: "VENTAS",
                sql: "[descuento_items] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RENGLONES_LISTA_Descuento",
                table: "RENGLONES_LISTA",
                sql: "([tipo_descuento] IS NULL AND [valor_descuento] IS NULL) OR ([tipo_descuento] IS NOT NULL AND [valor_descuento] IS NOT NULL AND [valor_descuento] > 0 AND ([tipo_descuento] = 'Monto' OR ([tipo_descuento] = 'Porcentaje' AND [valor_descuento] <= 100)))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PRESUPUESTOS_Descuento",
                table: "PRESUPUESTOS",
                sql: "([tipo_descuento] IS NULL AND [valor_descuento] IS NULL) OR ([tipo_descuento] IS NOT NULL AND [valor_descuento] IS NOT NULL AND [valor_descuento] > 0 AND ([tipo_descuento] = 'Monto' OR ([tipo_descuento] = 'Porcentaje' AND [valor_descuento] <= 100)))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PRESUPUESTOS_ImporteDescuento",
                table: "PRESUPUESTOS",
                sql: "[descuento_items] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LISTAS_ARTICULOS_Descuento",
                table: "LISTAS_ARTICULOS",
                sql: "([tipo_descuento] IS NULL AND [valor_descuento] IS NULL) OR ([tipo_descuento] IS NOT NULL AND [valor_descuento] IS NOT NULL AND [valor_descuento] > 0 AND ([tipo_descuento] = 'Monto' OR ([tipo_descuento] = 'Porcentaje' AND [valor_descuento] <= 100)))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DETALLE_VENTAS_Descuento",
                table: "DETALLE_VENTAS",
                sql: "([tipo_descuento] IS NULL AND [valor_descuento] IS NULL) OR ([tipo_descuento] IS NOT NULL AND [valor_descuento] IS NOT NULL AND [valor_descuento] > 0 AND ([tipo_descuento] = 'Monto' OR ([tipo_descuento] = 'Porcentaje' AND [valor_descuento] <= 100)))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DETALLE_VENTAS_ImporteDescuento",
                table: "DETALLE_VENTAS",
                sql: "[monto_descuento] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DETALLE_PRESUPUESTOS_Descuento",
                table: "DETALLE_PRESUPUESTOS",
                sql: "([tipo_descuento] IS NULL AND [valor_descuento] IS NULL) OR ([tipo_descuento] IS NOT NULL AND [valor_descuento] IS NOT NULL AND [valor_descuento] > 0 AND ([tipo_descuento] = 'Monto' OR ([tipo_descuento] = 'Porcentaje' AND [valor_descuento] <= 100)))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DETALLE_PRESUPUESTOS_ImporteDescuento",
                table: "DETALLE_PRESUPUESTOS",
                sql: "[monto_descuento] >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_VENTAS_fecha_hora",
                table: "VENTAS");

            migrationBuilder.DropCheckConstraint(
                name: "CK_VENTAS_Descuento",
                table: "VENTAS");

            migrationBuilder.DropCheckConstraint(
                name: "CK_VENTAS_ImporteDescuento",
                table: "VENTAS");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RENGLONES_LISTA_Descuento",
                table: "RENGLONES_LISTA");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PRESUPUESTOS_Descuento",
                table: "PRESUPUESTOS");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PRESUPUESTOS_ImporteDescuento",
                table: "PRESUPUESTOS");

            migrationBuilder.DropCheckConstraint(
                name: "CK_LISTAS_ARTICULOS_Descuento",
                table: "LISTAS_ARTICULOS");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DETALLE_VENTAS_Descuento",
                table: "DETALLE_VENTAS");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DETALLE_VENTAS_ImporteDescuento",
                table: "DETALLE_VENTAS");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DETALLE_PRESUPUESTOS_Descuento",
                table: "DETALLE_PRESUPUESTOS");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DETALLE_PRESUPUESTOS_ImporteDescuento",
                table: "DETALLE_PRESUPUESTOS");

            migrationBuilder.DropColumn(
                name: "descuento_items",
                table: "VENTAS");

            migrationBuilder.DropColumn(
                name: "tipo_descuento",
                table: "VENTAS");

            migrationBuilder.DropColumn(
                name: "valor_descuento",
                table: "VENTAS");

            migrationBuilder.DropColumn(
                name: "tipo_descuento",
                table: "RENGLONES_LISTA");

            migrationBuilder.DropColumn(
                name: "valor_descuento",
                table: "RENGLONES_LISTA");

            migrationBuilder.DropColumn(
                name: "descuento_items",
                table: "PRESUPUESTOS");

            migrationBuilder.DropColumn(
                name: "tipo_descuento",
                table: "PRESUPUESTOS");

            migrationBuilder.DropColumn(
                name: "valor_descuento",
                table: "PRESUPUESTOS");

            migrationBuilder.DropColumn(
                name: "tipo_descuento",
                table: "LISTAS_ARTICULOS");

            migrationBuilder.DropColumn(
                name: "valor_descuento",
                table: "LISTAS_ARTICULOS");

            migrationBuilder.DropColumn(
                name: "monto_descuento",
                table: "DETALLE_VENTAS");

            migrationBuilder.DropColumn(
                name: "tipo_descuento",
                table: "DETALLE_VENTAS");

            migrationBuilder.DropColumn(
                name: "valor_descuento",
                table: "DETALLE_VENTAS");

            migrationBuilder.DropColumn(
                name: "monto_descuento",
                table: "DETALLE_PRESUPUESTOS");

            migrationBuilder.DropColumn(
                name: "tipo_descuento",
                table: "DETALLE_PRESUPUESTOS");

            migrationBuilder.DropColumn(
                name: "valor_descuento",
                table: "DETALLE_PRESUPUESTOS");

            migrationBuilder.CreateIndex(
                name: "IX_VENTAS_fecha_hora",
                table: "VENTAS",
                column: "fecha_hora",
                filter: "[deleted_at] IS NULL")
                .Annotation("SqlServer:Include", new[] { "subtotal", "descuento", "total", "id_usuario" });
        }
    }
}
