using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Retail.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AgregarRedondeoMultiploDe50 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CONFIGURACION_COMERCIAL_RedondeoPrecio",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CONFIGURACION_COMERCIAL_RedondeoPrecio",
                table: "CONFIGURACION_COMERCIAL",
                sql: "[redondeo_precio] IN ('EnteroMasCercano', 'MultiploDe5Superior', 'MultiploDe5Inferior', 'MultiploDe10Superior', 'MultiploDe10Inferior', 'MultiploDe100Superior', 'MultiploDe100Inferior', 'MultiploDe50Superior', 'MultiploDe50Inferior')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CONFIGURACION_COMERCIAL_RedondeoPrecio",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CONFIGURACION_COMERCIAL_RedondeoPrecio",
                table: "CONFIGURACION_COMERCIAL",
                sql: "[redondeo_precio] IN ('EnteroMasCercano', 'MultiploDe5Superior', 'MultiploDe5Inferior', 'MultiploDe10Superior', 'MultiploDe10Inferior', 'MultiploDe100Superior', 'MultiploDe100Inferior')");
        }
    }
}
