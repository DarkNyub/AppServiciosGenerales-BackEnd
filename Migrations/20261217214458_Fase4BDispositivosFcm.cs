using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace API.Migrations
{
    /// <inheritdoc />
    public partial class Fase4BDispositivosFcm : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DispositivosUsuarios",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UsuarioId = table.Column<int>(type: "integer", nullable: false),
                    TokenFcm = table.Column<string>(type: "text", nullable: false),
                    Plataforma = table.Column<string>(type: "text", nullable: false),
                    Activo = table.Column<bool>(type: "boolean", nullable: false),
                    FechaCreacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UltimaActualizacionUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DispositivosUsuarios", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DispositivosUsuarios_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DispositivosUsuarios_TokenFcm",
                table: "DispositivosUsuarios",
                column: "TokenFcm",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DispositivosUsuarios_UsuarioId_Activo",
                table: "DispositivosUsuarios",
                columns: new[] { "UsuarioId", "Activo" });

            // Propósito: Documentar tabla de tokens push FCM por dispositivo con unicidad anti-fugas
            // Impacto OCP / Seguridad: Permite reasignación limpia en cambios de sesión bajo Ley 1581
            migrationBuilder.Sql(@"
                COMMENT ON TABLE ""DispositivosUsuarios"" IS 'Tokens FCM registrados por usuario/dispositivo para notificaciones push en tiempo real.';
                COMMENT ON COLUMN ""DispositivosUsuarios"".""TokenFcm"" IS 'Token único de Firebase Cloud Messaging; reasignable al cambiar de cuenta en el mismo equipo.';
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DispositivosUsuarios");
        }
    }
}
