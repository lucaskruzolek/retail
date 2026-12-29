using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Retail.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LiquidacionCuentaCorrienteFacturaUnica : Migration
    {
        /// <summary>
        /// Decide qué ventas de cuenta corriente siguen pendientes, porque hasta ahora las cobranzas no lo guardaban. Por
        /// cliente, de la más nueva a la más vieja, quedan pendientes las que hacen falta para cubrir el saldo; el resto se
        /// marca cancelado. Con saldo cero, todas quedan canceladas. No cambia ningún importe.
        /// </summary>
        /// <remarks>También la usa la carga de datos de demostración. Una migración publicada no se modifica.</remarks>
        internal const string CancelarVentasCubiertas = """
            WITH cargos AS (
                SELECT v.id_venta, v.id_cliente, v.fecha_hora, SUM(p.monto) AS importe
                FROM VENTAS v
                JOIN PAGOS_VENTA p ON p.id_venta = v.id_venta
                WHERE p.medio_pago = 'CuentaCorriente' AND p.deleted_at IS NULL AND v.deleted_at IS NULL AND v.id_cliente IS NOT NULL
                GROUP BY v.id_venta, v.id_cliente, v.fecha_hora
            ), acumulado AS (
                SELECT id_venta, id_cliente, ISNULL(SUM(importe) OVER (
                    PARTITION BY id_cliente ORDER BY fecha_hora DESC, id_venta DESC
                    ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING), 0) AS importe_mas_nuevo
                FROM cargos
            )
            UPDATE v SET cuenta_corriente_cancelada_en = SYSUTCDATETIME()
            FROM VENTAS v
            JOIN acumulado a ON a.id_venta = v.id_venta
            JOIN CLIENTES c ON c.id_cliente = a.id_cliente
            WHERE a.importe_mas_nuevo >= c.saldo_cuenta_corriente;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_COMPROBANTES_FISCALES_id_venta",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.AddColumn<DateTime>(
                name: "cuenta_corriente_cancelada_en",
                table: "VENTAS",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "id_venta",
                table: "COMPROBANTES_FISCALES",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<int>(
                name: "id_liquidacion",
                table: "COMPROBANTES_FISCALES",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "LIQUIDACIONES_CC",
                columns: table => new
                {
                    id_liquidacion = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    id_cliente = table.Column<int>(type: "int", nullable: false),
                    id_turno = table.Column<int>(type: "int", nullable: false),
                    id_usuario = table.Column<int>(type: "int", nullable: false),
                    fecha_hora = table.Column<DateTime>(type: "datetime2", nullable: false),
                    modo_precio = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    total_original = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    total_facturable = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    a_cuenta_aplicado = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    id_cobranza = table.Column<int>(type: "int", nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2", nullable: false),
                    deleted_at = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LIQUIDACIONES_CC", x => x.id_liquidacion);
                    table.CheckConstraint("CK_LIQUIDACIONES_CC_Importes", "[total_original] >= 0 AND [total] >= 0 AND [total_facturable] BETWEEN 0 AND [total] AND [a_cuenta_aplicado] BETWEEN 0 AND [total]");
                    table.CheckConstraint("CK_LIQUIDACIONES_CC_ModoPrecio", "[modo_precio] <> 'Original' OR [total] = [total_original]");
                    table.ForeignKey(
                        name: "FK_LIQUIDACIONES_CC_CLIENTES_id_cliente",
                        column: x => x.id_cliente,
                        principalTable: "CLIENTES",
                        principalColumn: "id_cliente",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LIQUIDACIONES_CC_COBRANZAS_CLIENTES_id_cobranza",
                        column: x => x.id_cobranza,
                        principalTable: "COBRANZAS_CLIENTES",
                        principalColumn: "id_cobranza",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LIQUIDACIONES_CC_TURNOS_CAJA_id_turno",
                        column: x => x.id_turno,
                        principalTable: "TURNOS_CAJA",
                        principalColumn: "id_turno",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LIQUIDACIONES_CC_USUARIOS_id_usuario",
                        column: x => x.id_usuario,
                        principalTable: "USUARIOS",
                        principalColumn: "id_usuario",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LIQUIDACIONES_CC_RENGLONES",
                columns: table => new
                {
                    id_renglon_liquidacion = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    id_liquidacion = table.Column<int>(type: "int", nullable: false),
                    id_venta = table.Column<int>(type: "int", nullable: false),
                    id_articulo = table.Column<int>(type: "int", nullable: false),
                    descripcion = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    cantidad = table.Column<int>(type: "int", nullable: false),
                    precio_original = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    precio_aplicado = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    bonificacion = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    importe = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    tratamiento_iva = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime2", nullable: false),
                    deleted_at = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LIQUIDACIONES_CC_RENGLONES", x => x.id_renglon_liquidacion);
                    table.CheckConstraint("CK_LIQUIDACIONES_CC_RENGLONES_Valores", "[cantidad] > 0 AND [precio_original] >= 0 AND [precio_aplicado] >= 0 AND [bonificacion] >= 0 AND [importe] >= 0");
                    table.ForeignKey(
                        name: "FK_LIQUIDACIONES_CC_RENGLONES_ARTICULOS_id_articulo",
                        column: x => x.id_articulo,
                        principalTable: "ARTICULOS",
                        principalColumn: "id_articulo",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LIQUIDACIONES_CC_RENGLONES_LIQUIDACIONES_CC_id_liquidacion",
                        column: x => x.id_liquidacion,
                        principalTable: "LIQUIDACIONES_CC",
                        principalColumn: "id_liquidacion",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LIQUIDACIONES_CC_RENGLONES_VENTAS_id_venta",
                        column: x => x.id_venta,
                        principalTable: "VENTAS",
                        principalColumn: "id_venta",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LIQUIDACIONES_CC_VENTAS",
                columns: table => new
                {
                    id_venta_liquidada = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    id_liquidacion = table.Column<int>(type: "int", nullable: false),
                    id_venta = table.Column<int>(type: "int", nullable: false),
                    solo_cobro = table.Column<bool>(type: "bit", nullable: false),
                    importe_original = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    importe_liquidado = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime2", nullable: false),
                    deleted_at = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LIQUIDACIONES_CC_VENTAS", x => x.id_venta_liquidada);
                    table.CheckConstraint("CK_LIQUIDACIONES_CC_VENTAS_Importes", "[importe_original] >= 0 AND [importe_liquidado] >= 0");
                    table.ForeignKey(
                        name: "FK_LIQUIDACIONES_CC_VENTAS_LIQUIDACIONES_CC_id_liquidacion",
                        column: x => x.id_liquidacion,
                        principalTable: "LIQUIDACIONES_CC",
                        principalColumn: "id_liquidacion",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LIQUIDACIONES_CC_VENTAS_VENTAS_id_venta",
                        column: x => x.id_venta,
                        principalTable: "VENTAS",
                        principalColumn: "id_venta",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "UX_COMPROBANTES_FISCALES_id_liquidacion",
                table: "COMPROBANTES_FISCALES",
                column: "id_liquidacion",
                unique: true,
                filter: "[id_liquidacion] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_COMPROBANTES_FISCALES_id_venta",
                table: "COMPROBANTES_FISCALES",
                column: "id_venta",
                unique: true,
                filter: "[id_venta] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_COMPROBANTES_FISCALES_Origen",
                table: "COMPROBANTES_FISCALES",
                sql: "([id_venta] IS NULL AND [id_liquidacion] IS NOT NULL) OR ([id_venta] IS NOT NULL AND [id_liquidacion] IS NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_LIQUIDACIONES_CC_fecha_hora",
                table: "LIQUIDACIONES_CC",
                column: "fecha_hora");

            migrationBuilder.CreateIndex(
                name: "IX_LIQUIDACIONES_CC_id_cliente",
                table: "LIQUIDACIONES_CC",
                column: "id_cliente");

            migrationBuilder.CreateIndex(
                name: "IX_LIQUIDACIONES_CC_id_cobranza",
                table: "LIQUIDACIONES_CC",
                column: "id_cobranza",
                unique: true,
                filter: "[id_cobranza] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LIQUIDACIONES_CC_id_turno",
                table: "LIQUIDACIONES_CC",
                column: "id_turno");

            migrationBuilder.CreateIndex(
                name: "IX_LIQUIDACIONES_CC_id_usuario",
                table: "LIQUIDACIONES_CC",
                column: "id_usuario");

            migrationBuilder.CreateIndex(
                name: "IX_LIQUIDACIONES_CC_RENGLONES_id_articulo",
                table: "LIQUIDACIONES_CC_RENGLONES",
                column: "id_articulo");

            migrationBuilder.CreateIndex(
                name: "IX_LIQUIDACIONES_CC_RENGLONES_id_liquidacion",
                table: "LIQUIDACIONES_CC_RENGLONES",
                column: "id_liquidacion");

            migrationBuilder.CreateIndex(
                name: "IX_LIQUIDACIONES_CC_RENGLONES_id_venta",
                table: "LIQUIDACIONES_CC_RENGLONES",
                column: "id_venta");

            migrationBuilder.CreateIndex(
                name: "IX_LIQUIDACIONES_CC_VENTAS_id_liquidacion",
                table: "LIQUIDACIONES_CC_VENTAS",
                column: "id_liquidacion");

            migrationBuilder.CreateIndex(
                name: "UX_LIQUIDACIONES_CC_VENTAS_id_venta",
                table: "LIQUIDACIONES_CC_VENTAS",
                column: "id_venta",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_COMPROBANTES_FISCALES_LIQUIDACIONES_CC_id_liquidacion",
                table: "COMPROBANTES_FISCALES",
                column: "id_liquidacion",
                principalTable: "LIQUIDACIONES_CC",
                principalColumn: "id_liquidacion",
                onDelete: ReferentialAction.Restrict);

            // EXEC: la columna nueva no existe todavía cuando SQL Server compila un script que contenga toda la migración.
            migrationBuilder.Sql($"EXEC(N'{CancelarVentasCubiertas.Replace("'", "''")}');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Las facturas de liquidaciones no tienen una venta a la que volver: revertir exige que no exista ninguna.
            migrationBuilder.Sql(
                "IF EXISTS (SELECT 1 FROM LIQUIDACIONES_CC) THROW 51000, 'Hay liquidaciones registradas: no se puede volver a la versión anterior sin perderlas.', 1;");

            migrationBuilder.DropForeignKey(
                name: "FK_COMPROBANTES_FISCALES_LIQUIDACIONES_CC_id_liquidacion",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropTable(
                name: "LIQUIDACIONES_CC_RENGLONES");

            migrationBuilder.DropTable(
                name: "LIQUIDACIONES_CC_VENTAS");

            migrationBuilder.DropTable(
                name: "LIQUIDACIONES_CC");

            migrationBuilder.DropIndex(
                name: "UX_COMPROBANTES_FISCALES_id_liquidacion",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropIndex(
                name: "UX_COMPROBANTES_FISCALES_id_venta",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropCheckConstraint(
                name: "CK_COMPROBANTES_FISCALES_Origen",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropColumn(
                name: "cuenta_corriente_cancelada_en",
                table: "VENTAS");

            migrationBuilder.DropColumn(
                name: "id_liquidacion",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.AlterColumn<int>(
                name: "id_venta",
                table: "COMPROBANTES_FISCALES",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_COMPROBANTES_FISCALES_id_venta",
                table: "COMPROBANTES_FISCALES",
                column: "id_venta",
                unique: true);
        }
    }
}
