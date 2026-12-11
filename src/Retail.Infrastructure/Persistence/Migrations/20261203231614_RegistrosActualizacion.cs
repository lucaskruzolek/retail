using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Retail.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RegistrosActualizacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "REGISTROS_ACTUALIZACION",
                columns: table => new
                {
                    id_registro_actualizacion = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    version = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    estado = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    fecha_programada_utc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    id_usuario_aprobo = table.Column<int>(type: "int", nullable: true),
                    nombre_usuario_aprobo = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    fecha_aprobacion_utc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    fecha_fin_utc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    version_anterior = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    detalle = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2", nullable: false),
                    deleted_at = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_REGISTROS_ACTUALIZACION", x => x.id_registro_actualizacion);
                    table.CheckConstraint("CK_REGISTROS_ACTUALIZACION_Estado", "[estado] IN ('Aprobada', 'Aplicada', 'Fallida', 'Cancelada')");
                    table.CheckConstraint("CK_REGISTROS_ACTUALIZACION_FechaFin", "([estado] = 'Aprobada' AND [fecha_fin_utc] IS NULL) OR ([estado] <> 'Aprobada' AND [fecha_fin_utc] IS NOT NULL)");
                });

            migrationBuilder.CreateIndex(
                name: "IX_REGISTROS_ACTUALIZACION_estado",
                table: "REGISTROS_ACTUALIZACION",
                column: "estado");

            migrationBuilder.CreateIndex(
                name: "IX_REGISTROS_ACTUALIZACION_fecha_aprobacion_utc",
                table: "REGISTROS_ACTUALIZACION",
                column: "fecha_aprobacion_utc",
                descending: Array.Empty<bool>());
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "REGISTROS_ACTUALIZACION");
        }
    }
}
