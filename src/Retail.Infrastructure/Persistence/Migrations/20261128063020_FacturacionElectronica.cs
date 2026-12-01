using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
#pragma warning disable CA1861

namespace Retail.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FacturacionElectronica : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // COMPROBANTES_FISCALES nunca fue escrita por la aplicación (hasta esta migración no había emisión): el
            // modelo anterior era un borrador sin invariantes. Por eso las columnas nuevas no nulas ('estado',
            // 'receptor_condicion_iva') se agregan sin un valor significativo. Si alguna base tuviera filas, se
            // aborta antes de tocar nada en lugar de dejar comprobantes con un estado inválido (FE-29).
            migrationBuilder.Sql(
                "IF EXISTS (SELECT 1 FROM [COMPROBANTES_FISCALES]) " +
                "THROW 50000, 'COMPROBANTES_FISCALES tiene filas del modelo anterior: no se puede migrar a FacturacionElectronica sin revisarlas.', 1;");

            migrationBuilder.DropForeignKey(
                name: "FK_COMPROBANTES_FISCALES_VENTAS_id_venta",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropCheckConstraint(
                name: "CK_COMPROBANTES_FISCALES_Numeracion",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropColumn(
                name: "estado_fiscal",
                table: "VENTAS");

            migrationBuilder.DropColumn(
                name: "fecha_emision",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropColumn(
                name: "resultado_arca",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.RenameColumn(
                name: "motivo_error",
                table: "COMPROBANTES_FISCALES",
                newName: "motivo_ultimo_error");

            migrationBuilder.RenameIndex(
                name: "IX_COMPROBANTES_FISCALES_id_venta",
                table: "COMPROBANTES_FISCALES",
                newName: "UX_COMPROBANTES_FISCALES_id_venta");

            migrationBuilder.AddColumn<int>(
                name: "punto_venta",
                table: "TERMINALES",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tratamiento_iva",
                table: "DETALLE_VENTAS",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Gravado21");

            migrationBuilder.AddColumn<string>(
                name: "condicion_fiscal_emisor",
                table: "CONFIGURACION_COMERCIAL",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "ResponsableInscripto");

            migrationBuilder.AddColumn<string>(
                name: "cuit_emisor",
                table: "CONFIGURACION_COMERCIAL",
                type: "nvarchar(11)",
                maxLength: 11,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "tope_consumidor_final_anonimo",
                table: "CONFIGURACION_COMERCIAL",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 10000000m);

            migrationBuilder.AlterColumn<int>(
                name: "numero_comprobante",
                table: "COMPROBANTES_FISCALES",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AlterColumn<DateOnly>(
                name: "fecha_vto_cae",
                table: "COMPROBANTES_FISCALES",
                type: "date",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "datetime2",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "cae",
                table: "COMPROBANTES_FISCALES",
                type: "nvarchar(14)",
                maxLength: 14,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AddColumn<int>(
                name: "cantidad_intentos",
                table: "COMPROBANTES_FISCALES",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "estado",
                table: "COMPROBANTES_FISCALES",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "fecha_autorizacion",
                table: "COMPROBANTES_FISCALES",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_comprobante",
                table: "COMPROBANTES_FISCALES",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "fecha_ultimo_intento",
                table: "COMPROBANTES_FISCALES",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "importe_total",
                table: "COMPROBANTES_FISCALES",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "receptor_condicion_iva",
                table: "COMPROBANTES_FISCALES",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "receptor_numero_documento",
                table: "COMPROBANTES_FISCALES",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "receptor_tipo_documento",
                table: "COMPROBANTES_FISCALES",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "row_version",
                table: "COMPROBANTES_FISCALES",
                type: "rowversion",
                rowVersion: true,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tratamiento_iva",
                table: "ARTICULOS",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Gravado21");

            migrationBuilder.UpdateData(
                table: "CONFIGURACION_COMERCIAL",
                keyColumn: "id_configuracion_comercial",
                keyValue: 1,
                columns: new[] { "condicion_fiscal_emisor", "cuit_emisor", "tope_consumidor_final_anonimo" },
                values: new object[] { "ResponsableInscripto", null, 10000000m });

            migrationBuilder.CreateIndex(
                name: "UX_TERMINALES_punto_venta",
                table: "TERMINALES",
                column: "punto_venta",
                unique: true,
                filter: "[punto_venta] IS NOT NULL AND [deleted_at] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_COMPROBANTES_FISCALES_estado",
                table: "COMPROBANTES_FISCALES",
                column: "estado");

            migrationBuilder.CreateIndex(
                name: "UX_COMPROBANTES_FISCALES_Talonario",
                table: "COMPROBANTES_FISCALES",
                columns: new[] { "punto_venta", "tipo_comprobante", "numero_comprobante" },
                unique: true,
                filter: "[numero_comprobante] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_COMPROBANTES_FISCALES_Numeracion",
                table: "COMPROBANTES_FISCALES",
                sql: "[punto_venta] BETWEEN 1 AND 99999 AND ([numero_comprobante] IS NULL OR [numero_comprobante] >= 1)");

            migrationBuilder.AddForeignKey(
                name: "FK_COMPROBANTES_FISCALES_VENTAS_id_venta",
                table: "COMPROBANTES_FISCALES",
                column: "id_venta",
                principalTable: "VENTAS",
                principalColumn: "id_venta",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_COMPROBANTES_FISCALES_VENTAS_id_venta",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropIndex(
                name: "UX_TERMINALES_punto_venta",
                table: "TERMINALES");

            migrationBuilder.DropIndex(
                name: "IX_COMPROBANTES_FISCALES_estado",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropIndex(
                name: "UX_COMPROBANTES_FISCALES_Talonario",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropCheckConstraint(
                name: "CK_COMPROBANTES_FISCALES_Numeracion",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropColumn(
                name: "punto_venta",
                table: "TERMINALES");

            migrationBuilder.DropColumn(
                name: "tratamiento_iva",
                table: "DETALLE_VENTAS");

            migrationBuilder.DropColumn(
                name: "condicion_fiscal_emisor",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.DropColumn(
                name: "cuit_emisor",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.DropColumn(
                name: "tope_consumidor_final_anonimo",
                table: "CONFIGURACION_COMERCIAL");

            migrationBuilder.DropColumn(
                name: "cantidad_intentos",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropColumn(
                name: "estado",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropColumn(
                name: "fecha_autorizacion",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropColumn(
                name: "fecha_comprobante",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropColumn(
                name: "fecha_ultimo_intento",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropColumn(
                name: "importe_total",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropColumn(
                name: "receptor_condicion_iva",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropColumn(
                name: "receptor_numero_documento",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropColumn(
                name: "receptor_tipo_documento",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropColumn(
                name: "row_version",
                table: "COMPROBANTES_FISCALES");

            migrationBuilder.DropColumn(
                name: "tratamiento_iva",
                table: "ARTICULOS");

            migrationBuilder.RenameColumn(
                name: "motivo_ultimo_error",
                table: "COMPROBANTES_FISCALES",
                newName: "motivo_error");

            migrationBuilder.RenameIndex(
                name: "UX_COMPROBANTES_FISCALES_id_venta",
                table: "COMPROBANTES_FISCALES",
                newName: "IX_COMPROBANTES_FISCALES_id_venta");

            migrationBuilder.AddColumn<string>(
                name: "estado_fiscal",
                table: "VENTAS",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AlterColumn<int>(
                name: "numero_comprobante",
                table: "COMPROBANTES_FISCALES",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateTime>(
                name: "fecha_vto_cae",
                table: "COMPROBANTES_FISCALES",
                type: "datetime2",
                nullable: true,
                oldClrType: typeof(DateOnly),
                oldType: "date",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "cae",
                table: "COMPROBANTES_FISCALES",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(14)",
                oldMaxLength: 14,
                oldNullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "fecha_emision",
                table: "COMPROBANTES_FISCALES",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<string>(
                name: "resultado_arca",
                table: "COMPROBANTES_FISCALES",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_COMPROBANTES_FISCALES_Numeracion",
                table: "COMPROBANTES_FISCALES",
                sql: "[punto_venta] > 0 AND [numero_comprobante] >= 0");

            migrationBuilder.AddForeignKey(
                name: "FK_COMPROBANTES_FISCALES_VENTAS_id_venta",
                table: "COMPROBANTES_FISCALES",
                column: "id_venta",
                principalTable: "VENTAS",
                principalColumn: "id_venta",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
