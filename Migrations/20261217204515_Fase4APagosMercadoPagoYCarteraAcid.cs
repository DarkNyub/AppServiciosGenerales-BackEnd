using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace API.Migrations
{
    /// <inheritdoc />
    public partial class Fase4APagosMercadoPagoYCarteraAcid : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "FechaPagoConfirmadoUtc",
                table: "Citas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PagoConfirmado",
                table: "Citas",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "MovimientosCartera",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OperadorId = table.Column<int>(type: "integer", nullable: false),
                    CitaId = table.Column<int>(type: "integer", nullable: true),
                    TipoMovimiento = table.Column<int>(type: "integer", nullable: false),
                    MontoBruto = table.Column<int>(type: "integer", nullable: false),
                    PorcentajeComisionAplicado = table.Column<int>(type: "integer", nullable: false),
                    ComisionPlataforma = table.Column<int>(type: "integer", nullable: false),
                    MontoNeto = table.Column<int>(type: "integer", nullable: false),
                    Moneda = table.Column<string>(type: "text", nullable: false),
                    ReferenciaIdempotencia = table.Column<string>(type: "text", nullable: false),
                    Descripcion = table.Column<string>(type: "text", nullable: false),
                    FechaRegistroUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MovimientosCartera", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MovimientosCartera_Citas_CitaId",
                        column: x => x.CitaId,
                        principalTable: "Citas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MovimientosCartera_Operadores_OperadorId",
                        column: x => x.OperadorId,
                        principalTable: "Operadores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PagosCitas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CitaId = table.Column<int>(type: "integer", nullable: false),
                    Proveedor = table.Column<string>(type: "text", nullable: false),
                    Estado = table.Column<int>(type: "integer", nullable: false),
                    Monto = table.Column<int>(type: "integer", nullable: false),
                    Moneda = table.Column<string>(type: "text", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "text", nullable: false),
                    PreferenciaId = table.Column<string>(type: "text", nullable: true),
                    ReferenciaExterna = table.Column<string>(type: "text", nullable: true),
                    UrlCheckout = table.Column<string>(type: "text", nullable: true),
                    MontoReembolsado = table.Column<int>(type: "integer", nullable: false),
                    ReferenciaReembolsoExterna = table.Column<string>(type: "text", nullable: true),
                    PayloadAuditoriaJson = table.Column<string>(type: "jsonb", nullable: true),
                    FechaCreacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FechaConfirmacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FechaReembolsoUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PagosCitas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PagosCitas_Citas_CitaId",
                        column: x => x.CitaId,
                        principalTable: "Citas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosCartera_CitaId",
                table: "MovimientosCartera",
                column: "CitaId");

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosCartera_OperadorId",
                table: "MovimientosCartera",
                column: "OperadorId");

            migrationBuilder.CreateIndex(
                name: "IX_MovimientosCartera_ReferenciaIdempotencia",
                table: "MovimientosCartera",
                column: "ReferenciaIdempotencia",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PagosCitas_CitaId",
                table: "PagosCitas",
                column: "CitaId");

            migrationBuilder.CreateIndex(
                name: "IX_PagosCitas_IdempotencyKey",
                table: "PagosCitas",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PagosCitas_ReferenciaExterna",
                table: "PagosCitas",
                column: "ReferenciaExterna",
                unique: true);
            
            // Propósito: Sembrar parámetros de comisión y pago obligatorio en BD y documentar tablas financieras Fase 4A
            // Impacto OCP / Seguridad: Permite ajustar comisión y activar/pausar cobro previo sin recompilar; idempotencia contable ACID
            migrationBuilder.Sql(@"
                INSERT INTO ""ParametrosSistema"" (""Clave"", ""Valor"", ""TipoDato"", ""EsPublico"", ""Descripcion"", ""Activo"")
                VALUES
                    ('PORCENTAJE_COMISION_PLATAFORMA', '15', 'ENTERO', true, 'Porcentaje de comisión descontado al liquidar una cita finalizada hacia la cartera del operador.', true),
                    ('EXIGIR_PAGO_PARA_MATCHING', 'false', 'BOOLEANO', true, 'Si es true, solo las citas con PagoConfirmado=true se muestran y pueden asignarse en matching.', true)
                ON CONFLICT (""Clave"") DO NOTHING;

                COMMENT ON TABLE ""PagosCitas"" IS 'Registro transaccional de cobros 100 % anticipados (MercadoPago) y reembolsos con idempotencia estricta.';
                COMMENT ON COLUMN ""PagosCitas"".""IdempotencyKey"" IS 'Clave única generada en servidor para evitar preferencias y cobros duplicados.';
                COMMENT ON COLUMN ""PagosCitas"".""ReferenciaExterna"" IS 'ID oficial del pago confirmado por MercadoPago (UNIQUE cuando existe).';
                COMMENT ON TABLE ""MovimientosCartera"" IS 'Libro mayor (ledger ACID) inmutable de la cartera digital del operador; el saldo es SUM(MontoNeto).';
                COMMENT ON COLUMN ""MovimientosCartera"".""ReferenciaIdempotencia"" IS 'Clave única contable (ej: ABONO-CITA-123) que impide doble abono por concurrencia o reintentos.';
                COMMENT ON COLUMN ""Citas"".""PagoConfirmado"" IS 'True únicamente tras verificación oficial de pago aprobado contra la pasarela externa.';
            ");
            
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MovimientosCartera");

            migrationBuilder.DropTable(
                name: "PagosCitas");

            migrationBuilder.DropColumn(
                name: "FechaPagoConfirmadoUtc",
                table: "Citas");

            migrationBuilder.DropColumn(
                name: "PagoConfirmado",
                table: "Citas");
        }
    }
}
