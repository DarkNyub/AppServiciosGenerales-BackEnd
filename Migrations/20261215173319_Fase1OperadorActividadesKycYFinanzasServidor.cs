using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace API.Migrations
{
    /// <inheritdoc />
    public partial class Fase1OperadorActividadesKycYFinanzasServidor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Operadores_TiposOperador_TipoOperadorId",
                table: "Operadores");

            migrationBuilder.DropTable(
                name: "TiposOperador");

            migrationBuilder.DropIndex(
                name: "IX_Operadores_TipoOperadorId",
                table: "Operadores");

            migrationBuilder.DropColumn(
                name: "TipoOperadorId",
                table: "Operadores");

            migrationBuilder.DropColumn(
                name: "RecargoTransporte",
                table: "Citas");

            migrationBuilder.AddColumn<bool>(
                name: "CuentaPagoValidada",
                table: "Operadores",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "FechaAprobacionKycUtc",
                table: "Operadores",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "KycAntecedentesAprobado",
                table: "Operadores",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "KycIdentidadAprobado",
                table: "Operadores",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "KycProveedorReferencia",
                table: "Operadores",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MedioPagoId",
                table: "Operadores",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NumeroCuentaPago",
                table: "Operadores",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "OperadorActividades",
                columns: table => new
                {
                    OperadorId = table.Column<int>(type: "integer", nullable: false),
                    ActividadId = table.Column<int>(type: "integer", nullable: false),
                    Activo = table.Column<bool>(type: "boolean", nullable: false),
                    FechaAsignacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OperadorActividades", x => new { x.OperadorId, x.ActividadId });
                    table.ForeignKey(
                        name: "FK_OperadorActividades_Actividades_ActividadId",
                        column: x => x.ActividadId,
                        principalTable: "Actividades",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OperadorActividades_Operadores_OperadorId",
                        column: x => x.OperadorId,
                        principalTable: "Operadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Operadores_MedioPagoId",
                table: "Operadores",
                column: "MedioPagoId");

            migrationBuilder.CreateIndex(
                name: "IX_OperadorActividades_ActividadId",
                table: "OperadorActividades",
                column: "ActividadId");

            migrationBuilder.AddForeignKey(
                name: "FK_Operadores_MediosPago_MedioPagoId",
                table: "Operadores",
                column: "MedioPagoId",
                principalTable: "MediosPago",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
                
            // Propósito: Reconciliar eliminación manual de PrecioServicioOld en Neon y documentar esquema Fase 1
            // Impacto OCP / Seguridad: Garantiza BD limpia desde cero, finanzas JSONB cuadradas y relación M:N
            migrationBuilder.Sql(@"
                ALTER TABLE ""Citas"" DROP COLUMN IF EXISTS ""PrecioServicioOld"";

                COMMENT ON TABLE ""OperadorActividades"" IS 'Relación M:N entre prestadores y actividades habilitadas para matching multi-vertical (OCP).';
                COMMENT ON COLUMN ""Operadores"".""Disponible"" IS 'Disponibilidad operativa; solo puede ser true si KycIdentidadAprobado, KycAntecedentesAprobado y CuentaPagoValidada son true.';
                COMMENT ON COLUMN ""Operadores"".""NumeroCuentaPago"" IS 'Cuenta bancaria o billetera para dispersión de ganancias del prestador.';
                COMMENT ON COLUMN ""Citas"".""PrecioServicio"" IS 'Desglose financiero variable en JSONB calculado 100% en servidor; su suma debe cuadrar con PrecioTotal.';
                COMMENT ON COLUMN ""Citas"".""PrecioTotal"" IS 'Total exacto del servicio en pesos colombianos (int COP).';
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Operadores_MediosPago_MedioPagoId",
                table: "Operadores");

            migrationBuilder.DropTable(
                name: "OperadorActividades");

            migrationBuilder.DropIndex(
                name: "IX_Operadores_MedioPagoId",
                table: "Operadores");

            migrationBuilder.DropColumn(
                name: "CuentaPagoValidada",
                table: "Operadores");

            migrationBuilder.DropColumn(
                name: "FechaAprobacionKycUtc",
                table: "Operadores");

            migrationBuilder.DropColumn(
                name: "KycAntecedentesAprobado",
                table: "Operadores");

            migrationBuilder.DropColumn(
                name: "KycIdentidadAprobado",
                table: "Operadores");

            migrationBuilder.DropColumn(
                name: "KycProveedorReferencia",
                table: "Operadores");

            migrationBuilder.DropColumn(
                name: "MedioPagoId",
                table: "Operadores");

            migrationBuilder.DropColumn(
                name: "NumeroCuentaPago",
                table: "Operadores");

            migrationBuilder.AddColumn<int>(
                name: "TipoOperadorId",
                table: "Operadores",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "RecargoTransporte",
                table: "Citas",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "TiposOperador",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Activo = table.Column<bool>(type: "boolean", nullable: false),
                    Nombre = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TiposOperador", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Operadores_TipoOperadorId",
                table: "Operadores",
                column: "TipoOperadorId");

            migrationBuilder.AddForeignKey(
                name: "FK_Operadores_TiposOperador_TipoOperadorId",
                table: "Operadores",
                column: "TipoOperadorId",
                principalTable: "TiposOperador",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
