using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace API.Migrations
{
    /// <inheritdoc />
    public partial class Fase3BLlegadaVentanaUtcCierreYCalificaciones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "FechaConfirmacionClienteUtc",
                table: "Citas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FechaFinalizacionUtc",
                table: "Citas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FechaLimiteConfirmacionUtc",
                table: "Citas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FechaLlegadaOperadorUtc",
                table: "Citas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MontoPenalizacion",
                table: "Citas",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "MontoReembolso",
                table: "Citas",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "MotivoCancelacion",
                table: "Citas",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "TieneDiscrepanciaHorario",
                table: "Citas",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "CitaCalificaciones",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CitaId = table.Column<int>(type: "integer", nullable: false),
                    AutorUsuarioId = table.Column<int>(type: "integer", nullable: false),
                    EvaluadoUsuarioId = table.Column<int>(type: "integer", nullable: false),
                    RolAutor = table.Column<int>(type: "integer", nullable: false),
                    Puntaje = table.Column<int>(type: "integer", nullable: false),
                    Comentario = table.Column<string>(type: "text", nullable: true),
                    FechaCreacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CitaCalificaciones", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CitaCalificaciones_Citas_CitaId",
                        column: x => x.CitaId,
                        principalTable: "Citas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CitaCalificaciones_Usuarios_AutorUsuarioId",
                        column: x => x.AutorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CitaCalificaciones_Usuarios_EvaluadoUsuarioId",
                        column: x => x.EvaluadoUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CitaCalificaciones_AutorUsuarioId",
                table: "CitaCalificaciones",
                column: "AutorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_CitaCalificaciones_CitaId_AutorUsuarioId",
                table: "CitaCalificaciones",
                columns: new[] { "CitaId", "AutorUsuarioId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CitaCalificaciones_EvaluadoUsuarioId",
                table: "CitaCalificaciones",
                column: "EvaluadoUsuarioId");

            // Propósito: Documentar columnas de llegada/ventana UTC, penalización/reembolso y tabla de calificaciones bidireccionales
            // Impacto OCP / Seguridad: Permite evaluar vencimientos en Azure Free Tier sin timers en memoria y auditar discrepancias
            migrationBuilder.Sql(@"
                COMMENT ON COLUMN ""Citas"".""FechaLlegadaOperadorUtc"" IS 'Timestamp UTC del servidor cuando el operador reporta llegada al destino.';
                COMMENT ON COLUMN ""Citas"".""FechaLimiteConfirmacionUtc"" IS 'Límite UTC calculado desde VENTANA_CONFIRMACION_MINUTOS para expiración perezosa atómica.';
                COMMENT ON COLUMN ""Citas"".""FechaConfirmacionClienteUtc"" IS 'Timestamp UTC en que el cliente confirmó la llegada e inició el servicio.';
                COMMENT ON COLUMN ""Citas"".""TieneDiscrepanciaHorario"" IS 'Bandera automática para auditoría operativa cuando vence la ventana o existe discrepancia horaria.';
                COMMENT ON COLUMN ""Citas"".""MontoPenalizacion"" IS 'Valor en COP retenido según PORCENTAJE_PENALIZACION_CANCELACION al vencer la ventana.';
                COMMENT ON COLUMN ""Citas"".""MontoReembolso"" IS 'Saldo en COP a reembolsar vía pasarela; cuadra con PrecioTotal - MontoPenalizacion.';
                COMMENT ON TABLE ""CitaCalificaciones"" IS 'Calificaciones bidireccionales (Cliente <-> Operador) únicas por autor y cita finalizada.';
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CitaCalificaciones");

            migrationBuilder.DropColumn(
                name: "FechaConfirmacionClienteUtc",
                table: "Citas");

            migrationBuilder.DropColumn(
                name: "FechaFinalizacionUtc",
                table: "Citas");

            migrationBuilder.DropColumn(
                name: "FechaLimiteConfirmacionUtc",
                table: "Citas");

            migrationBuilder.DropColumn(
                name: "FechaLlegadaOperadorUtc",
                table: "Citas");

            migrationBuilder.DropColumn(
                name: "MontoPenalizacion",
                table: "Citas");

            migrationBuilder.DropColumn(
                name: "MontoReembolso",
                table: "Citas");

            migrationBuilder.DropColumn(
                name: "MotivoCancelacion",
                table: "Citas");

            migrationBuilder.DropColumn(
                name: "TieneDiscrepanciaHorario",
                table: "Citas");
        }
    }
}
