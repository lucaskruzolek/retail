using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Retail.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AgregarOrigenNube : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "id_origen_nube",
                table: "PRESUPUESTOS",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "id_origen_nube",
                table: "LISTAS_ARTICULOS",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_PRESUPUESTOS_id_origen_nube",
                table: "PRESUPUESTOS",
                column: "id_origen_nube",
                unique: true,
                filter: "[id_origen_nube] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_LISTAS_ARTICULOS_id_origen_nube",
                table: "LISTAS_ARTICULOS",
                column: "id_origen_nube",
                unique: true,
                filter: "[id_origen_nube] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_PRESUPUESTOS_id_origen_nube",
                table: "PRESUPUESTOS");

            migrationBuilder.DropIndex(
                name: "UX_LISTAS_ARTICULOS_id_origen_nube",
                table: "LISTAS_ARTICULOS");

            migrationBuilder.DropColumn(
                name: "id_origen_nube",
                table: "PRESUPUESTOS");

            migrationBuilder.DropColumn(
                name: "id_origen_nube",
                table: "LISTAS_ARTICULOS");
        }
    }
}
