using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Retail.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AgregarPoliticaFacturacionManual : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CONFIGURACION_COMERCIAL_PoliticaFacturacion",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CONFIGURACION_COMERCIAL_PoliticaFacturacion",
                table: "CONFIGURACION_COMERCIAL",
                sql: "[politica_facturacion] IN ('SiempreFacturar', 'SegunMedioDePago', 'Manual')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // La restricción anterior no admite 'Manual': se vuelve al valor de fábrica antes de recrearla.
            migrationBuilder.Sql(
                "UPDATE [CONFIGURACION_COMERCIAL] SET [politica_facturacion] = 'SiempreFacturar' " +
                "WHERE [politica_facturacion] = 'Manual'");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CONFIGURACION_COMERCIAL_PoliticaFacturacion",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CONFIGURACION_COMERCIAL_PoliticaFacturacion",
                table: "CONFIGURACION_COMERCIAL",
                sql: "[politica_facturacion] IN ('SiempreFacturar', 'SegunMedioDePago')");
        }
    }
}
