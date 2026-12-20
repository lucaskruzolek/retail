using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
#pragma warning disable CA1861

namespace Retail.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AgregarGastos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GASTOS",
                columns: table => new
                {
                    id_gasto = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    fecha_emision = table.Column<DateTime>(type: "datetime2", nullable: false),
                    monto = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    categoria = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    descripcion = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    id_proveedor = table.Column<int>(type: "int", nullable: true),
                    id_usuario = table.Column<int>(type: "int", nullable: false),
                    tipo_comprobante = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    numero_comprobante = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime2", nullable: false),
                    deleted_at = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GASTOS", x => x.id_gasto);
                    table.CheckConstraint("CK_GASTOS_Monto", "[monto] > 0");
                    table.CheckConstraint("CK_GASTOS_TipoComprobante", "[tipo_comprobante] IN ('FACTURA', 'REMITO')");
                    table.ForeignKey(
                        name: "FK_GASTOS_PROVEEDORES_id_proveedor",
                        column: x => x.id_proveedor,
                        principalTable: "PROVEEDORES",
                        principalColumn: "id_proveedor",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GASTOS_USUARIOS_id_usuario",
                        column: x => x.id_usuario,
                        principalTable: "USUARIOS",
                        principalColumn: "id_usuario",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GASTOS_FechaEmision",
                table: "GASTOS",
                column: "fecha_emision");

            migrationBuilder.CreateIndex(
                name: "IX_GASTOS_id_usuario",
                table: "GASTOS",
                column: "id_usuario");

            migrationBuilder.CreateIndex(
                name: "UX_GASTOS_Comprobante",
                table: "GASTOS",
                columns: new[] { "id_proveedor", "tipo_comprobante", "numero_comprobante" },
                unique: true,
                filter: "[id_proveedor] IS NOT NULL AND [numero_comprobante] <> '' AND [deleted_at] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GASTOS");
        }
    }
}
