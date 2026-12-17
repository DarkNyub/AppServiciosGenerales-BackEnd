using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace API.Migrations
{
    /// <inheritdoc />
    public partial class Fase2BFormulariosLey1581YRecurrencia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "FechaAceptacionLey1581Utc",
                table: "Citas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "GrupoRecurrenciaId",
                table: "Citas",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "IndiceRecurrencia",
                table: "Citas",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CamposActividad",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ActividadId = table.Column<int>(type: "integer", nullable: false),
                    Etapa = table.Column<int>(type: "integer", nullable: false),
                    Clave = table.Column<string>(type: "text", nullable: false),
                    Etiqueta = table.Column<string>(type: "text", nullable: false),
                    TipoDato = table.Column<string>(type: "text", nullable: false),
                    OpcionesJson = table.Column<string>(type: "jsonb", nullable: true),
                    Requerido = table.Column<bool>(type: "boolean", nullable: false),
                    EsDatoSensible = table.Column<bool>(type: "boolean", nullable: false),
                    Orden = table.Column<int>(type: "integer", nullable: false),
                    Activo = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CamposActividad", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CamposActividad_Actividades_ActividadId",
                        column: x => x.ActividadId,
                        principalTable: "Actividades",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CitaRespuestasCampos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CitaId = table.Column<int>(type: "integer", nullable: false),
                    CampoActividadId = table.Column<int>(type: "integer", nullable: false),
                    Valor = table.Column<string>(type: "text", nullable: false),
                    EsDatoSensible = table.Column<bool>(type: "boolean", nullable: false),
                    FechaRegistroUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CitaRespuestasCampos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CitaRespuestasCampos_CamposActividad_CampoActividadId",
                        column: x => x.CampoActividadId,
                        principalTable: "CamposActividad",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CitaRespuestasCampos_Citas_CitaId",
                        column: x => x.CitaId,
                        principalTable: "Citas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Citas_GrupoRecurrenciaId",
                table: "Citas",
                column: "GrupoRecurrenciaId");

            migrationBuilder.CreateIndex(
                name: "IX_CamposActividad_ActividadId_Etapa_Clave",
                table: "CamposActividad",
                columns: new[] { "ActividadId", "Etapa", "Clave" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CitaRespuestasCampos_CampoActividadId",
                table: "CitaRespuestasCampos",
                column: "CampoActividadId");

            migrationBuilder.CreateIndex(
                name: "IX_CitaRespuestasCampos_CitaId_CampoActividadId",
                table: "CitaRespuestasCampos",
                columns: new[] { "CitaId", "CampoActividadId" },
                unique: true);
            
            // Propósito: Documentar tablas de formularios dinámicos OCP, trazabilidad Ley 1581 y recurrencia cita por cita
            // Impacto OCP / Seguridad: Permite configurar formularios por Actividad sin código y aislar datos clínicos sensibles
            migrationBuilder.Sql(@"
                COMMENT ON TABLE ""CamposActividad"" IS 'Campos configurables por Actividad y etapa (Solicitud/Cierre) bajo principio OCP.';
                COMMENT ON COLUMN ""CamposActividad"".""EsDatoSensible"" IS 'Marca campos clínicos o personales sujetos a protección reforzada Ley 1581 / Habeas Data.';
                COMMENT ON TABLE ""CitaRespuestasCampos"" IS 'Respuestas diligenciadas por Cita; acceso restringido por titularidad y estado activo.';
                COMMENT ON COLUMN ""Citas"".""GrupoRecurrenciaId"" IS 'Agrupa citas independientes generadas en una solicitud recurrente (máximo 14 días, pago cita por cita).';
                COMMENT ON COLUMN ""Citas"".""FechaAceptacionLey1581Utc"" IS 'Timestamp UTC del consentimiento explícito del cliente para tratamiento de datos sensibles.';
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CitaRespuestasCampos");

            migrationBuilder.DropTable(
                name: "CamposActividad");

            migrationBuilder.DropIndex(
                name: "IX_Citas_GrupoRecurrenciaId",
                table: "Citas");

            migrationBuilder.DropColumn(
                name: "FechaAceptacionLey1581Utc",
                table: "Citas");

            migrationBuilder.DropColumn(
                name: "GrupoRecurrenciaId",
                table: "Citas");

            migrationBuilder.DropColumn(
                name: "IndiceRecurrencia",
                table: "Citas");
        }
    }
}
