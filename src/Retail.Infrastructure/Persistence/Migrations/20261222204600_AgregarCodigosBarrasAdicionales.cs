using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Retail.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AgregarCodigosBarrasAdicionales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ARTICULOS_CODIGOS_BARRAS",
                columns: table => new
                {
                    id_codigo_barras = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    id_articulo = table.Column<int>(type: "int", nullable: false),
                    codigo = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime2", nullable: false),
                    deleted_at = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ARTICULOS_CODIGOS_BARRAS", x => x.id_codigo_barras);
                    table.ForeignKey(
                        name: "FK_ARTICULOS_CODIGOS_BARRAS_ARTICULOS_id_articulo",
                        column: x => x.id_articulo,
                        principalTable: "ARTICULOS",
                        principalColumn: "id_articulo",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ARTICULOS_CODIGOS_BARRAS_codigo",
                table: "ARTICULOS_CODIGOS_BARRAS",
                column: "codigo",
                unique: true,
                filter: "[deleted_at] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ARTICULOS_CODIGOS_BARRAS_id_articulo",
                table: "ARTICULOS_CODIGOS_BARRAS",
                column: "id_articulo");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ARTICULOS_CODIGOS_BARRAS");
        }
    }
}
