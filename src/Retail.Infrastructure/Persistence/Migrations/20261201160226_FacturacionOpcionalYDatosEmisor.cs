using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
#pragma warning disable CA1861

namespace Retail.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FacturacionOpcionalYDatosEmisor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "domicilio_comercial_emisor",
                table: "CONFIGURACION_COMERCIAL",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ingresos_brutos_emisor",
                table: "CONFIGURACION_COMERCIAL",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "inicio_actividades_emisor",
                table: "CONFIGURACION_COMERCIAL",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "politica_facturacion",
                table: "CONFIGURACION_COMERCIAL",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "SiempreFacturar");

            migrationBuilder.AddColumn<string>(
                name: "razon_social_emisor",
                table: "CONFIGURACION_COMERCIAL",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.UpdateData(
                table: "CONFIGURACION_COMERCIAL",
                keyColumn: "id_configuracion_comercial",
                keyValue: 1,
                columns: new[] { "domicilio_comercial_emisor", "ingresos_brutos_emisor", "inicio_actividades_emisor", "razon_social_emisor" },
                values: new object[] { null, null, null, null });

            migrationBuilder.AddCheckConstraint(
                name: "CK_CONFIGURACION_COMERCIAL_PoliticaFacturacion",
                table: "CONFIGURACION_COMERCIAL",
                sql: "[politica_facturacion] IN ('SiempreFacturar', 'SegunMedioDePago')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CONFIGURACION_COMERCIAL_PoliticaFacturacion",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.DropColumn(
                name: "domicilio_comercial_emisor",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.DropColumn(
                name: "ingresos_brutos_emisor",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.DropColumn(
                name: "inicio_actividades_emisor",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.DropColumn(
                name: "politica_facturacion",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.DropColumn(
                name: "razon_social_emisor",
                table: "CONFIGURACION_COMERCIAL");
        }
    }
}
