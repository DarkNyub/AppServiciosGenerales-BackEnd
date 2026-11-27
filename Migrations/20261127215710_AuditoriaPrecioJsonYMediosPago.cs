using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace API.Migrations
{
    /// <inheritdoc />
    public partial class AuditoriaPrecioJsonYMediosPago : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Renombrar la columna entera anterior para respaldo histórico
            migrationBuilder.RenameColumn(
                name: "PrecioServicio",
                table: "Citas",
                newName: "PrecioServicioOld");

            // 2. Crear la nueva columna PrecioServicio como jsonb
            migrationBuilder.AddColumn<string>(
                name: "PrecioServicio",
                table: "Citas",
                type: "jsonb",
                nullable: false,
                defaultValue: "{}");

            migrationBuilder.AddColumn<int>(
                name: "MedioPagoId",
                table: "Citas",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PrecioTotal",
                table: "Citas",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "MediosPago",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nombre = table.Column<string>(type: "text", nullable: false),
                    Codigo = table.Column<string>(type: "text", nullable: false),
                    EsPorApi = table.Column<bool>(type: "boolean", nullable: false),
                    TipoIntegracion = table.Column<string>(type: "text", nullable: false),
                    AceptaMultiplesMonedas = table.Column<bool>(type: "boolean", nullable: false),
                    MonedaPorDefecto = table.Column<string>(type: "text", nullable: false),
                    ConfiguracionJson = table.Column<string>(type: "jsonb", nullable: true),
                    Activo = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MediosPago", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Citas_MedioPagoId",
                table: "Citas",
                column: "MedioPagoId");

            migrationBuilder.AddForeignKey(
                name: "FK_Citas_MediosPago_MedioPagoId",
                table: "Citas",
                column: "MedioPagoId",
                principalTable: "MediosPago",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Citas_MediosPago_MedioPagoId",
                table: "Citas");

            migrationBuilder.DropTable(
                name: "MediosPago");

            migrationBuilder.DropIndex(
                name: "IX_Citas_MedioPagoId",
                table: "Citas");

            migrationBuilder.DropColumn(
                name: "MedioPagoId",
                table: "Citas");

            migrationBuilder.DropColumn(
                name: "PrecioTotal",
                table: "Citas");

            migrationBuilder.DropColumn(
                name: "PrecioServicio",
                table: "Citas");

            migrationBuilder.RenameColumn(
                name: "PrecioServicioOld",
                table: "Citas",
                newName: "PrecioServicio");
        }
    }
}
