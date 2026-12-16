using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace API.Migrations
{
    /// <inheritdoc />
    public partial class Fase2ACiudadesTarifasYUnicidadEmail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CiudadId",
                table: "Operadores",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CiudadId",
                table: "Citas",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Paises",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nombre = table.Column<string>(type: "text", nullable: false),
                    Iso2 = table.Column<string>(type: "text", nullable: false),
                    Iso3 = table.Column<string>(type: "text", nullable: false),
                    IndicativoTelefonico = table.Column<string>(type: "text", nullable: false),
                    Moneda = table.Column<string>(type: "text", nullable: false),
                    Activo = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Paises", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Departamentos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nombre = table.Column<string>(type: "text", nullable: false),
                    PaisId = table.Column<int>(type: "integer", nullable: false),
                    CodigoDane = table.Column<string>(type: "text", nullable: false),
                    Iso2 = table.Column<string>(type: "text", nullable: true),
                    Activo = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Departamentos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Departamentos_Paises_PaisId",
                        column: x => x.PaisId,
                        principalTable: "Paises",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Ciudades",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nombre = table.Column<string>(type: "text", nullable: false),
                    DepartamentoId = table.Column<int>(type: "integer", nullable: false),
                    PaisId = table.Column<int>(type: "integer", nullable: false),
                    CodigoDane = table.Column<string>(type: "text", nullable: false),
                    Latitud = table.Column<double>(type: "double precision", nullable: false),
                    Longitud = table.Column<double>(type: "double precision", nullable: false),
                    Activo = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ciudades", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Ciudades_Departamentos_DepartamentoId",
                        column: x => x.DepartamentoId,
                        principalTable: "Departamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Ciudades_Paises_PaisId",
                        column: x => x.PaisId,
                        principalTable: "Paises",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TarifasActividadCiudad",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ActividadId = table.Column<int>(type: "integer", nullable: false),
                    CiudadId = table.Column<int>(type: "integer", nullable: false),
                    PrecioBase = table.Column<int>(type: "integer", nullable: false),
                    RecargosJson = table.Column<string>(type: "jsonb", nullable: false),
                    Activo = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TarifasActividadCiudad", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TarifasActividadCiudad_Actividades_ActividadId",
                        column: x => x.ActividadId,
                        principalTable: "Actividades",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TarifasActividadCiudad_Ciudades_CiudadId",
                        column: x => x.CiudadId,
                        principalTable: "Ciudades",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql(@"UPDATE ""Usuarios"" SET ""Email"" = LOWER(TRIM(""Email""));");

            migrationBuilder.CreateIndex(
                name: "IX_Usuarios_Email",
                table: "Usuarios",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Operadores_CiudadId",
                table: "Operadores",
                column: "CiudadId");

            migrationBuilder.CreateIndex(
                name: "IX_Citas_CiudadId",
                table: "Citas",
                column: "CiudadId");

            migrationBuilder.CreateIndex(
                name: "IX_Ciudades_DepartamentoId",
                table: "Ciudades",
                column: "DepartamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_Ciudades_PaisId_CodigoDane",
                table: "Ciudades",
                columns: new[] { "PaisId", "CodigoDane" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Departamentos_PaisId_CodigoDane",
                table: "Departamentos",
                columns: new[] { "PaisId", "CodigoDane" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Paises_Iso2",
                table: "Paises",
                column: "Iso2",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TarifasActividadCiudad_ActividadId_CiudadId",
                table: "TarifasActividadCiudad",
                columns: new[] { "ActividadId", "CiudadId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TarifasActividadCiudad_CiudadId",
                table: "TarifasActividadCiudad",
                column: "CiudadId");

            migrationBuilder.AddForeignKey(
                name: "FK_Citas_Ciudades_CiudadId",
                table: "Citas",
                column: "CiudadId",
                principalTable: "Ciudades",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Operadores_Ciudades_CiudadId",
                table: "Operadores",
                column: "CiudadId",
                principalTable: "Ciudades",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Propósito: Sembrar jerarquía geográfica MVP (solo Colombia -> Bogotá D.C.), poblar tarifas iniciales y documentar tablas
            // Impacto OCP / Seguridad: Habilita multi-ciudad sin hardcode y prepara ingesta futura DIVIPOLA (DANE)
            migrationBuilder.Sql(@"
                INSERT INTO ""Paises"" (""Nombre"", ""Iso2"", ""Iso3"", ""IndicativoTelefonico"", ""Moneda"", ""Activo"")
                VALUES ('Colombia', 'CO', 'COL', '+57', 'COP', true)
                ON CONFLICT (""Iso2"") DO NOTHING;

                INSERT INTO ""Departamentos"" (""Nombre"", ""PaisId"", ""CodigoDane"", ""Iso2"", ""Activo"")
                SELECT 'Bogotá D.C.', p.""Id"", '11', 'DC', true
                FROM ""Paises"" p
                WHERE p.""Iso2"" = 'CO'
                ON CONFLICT (""PaisId"", ""CodigoDane"") DO NOTHING;

                INSERT INTO ""Ciudades"" (""Nombre"", ""DepartamentoId"", ""PaisId"", ""CodigoDane"", ""Latitud"", ""Longitud"", ""Activo"")
                SELECT 'Bogotá D.C.', d.""Id"", p.""Id"", '11001', 4.7110, -74.0721, true
                FROM ""Departamentos"" d
                JOIN ""Paises"" p ON p.""Id"" = d.""PaisId""
                WHERE p.""Iso2"" = 'CO' AND d.""CodigoDane"" = '11'
                ON CONFLICT (""PaisId"", ""CodigoDane"") DO NOTHING;

                INSERT INTO ""TarifasActividadCiudad"" (""ActividadId"", ""CiudadId"", ""PrecioBase"", ""RecargosJson"", ""Activo"")
                SELECT
                    a.""Id"",
                    c.""Id"",
                    a.""PrecioBase"",
                    '[{""codigo"":""RECARGO_MOVILIDAD"",""concepto"":""Recargo de movilidad"",""valor"":15000}]'::jsonb,
                    true
                FROM ""Actividades"" a
                CROSS JOIN ""Ciudades"" c
                WHERE c.""CodigoDane"" = '11001'
                ON CONFLICT (""ActividadId"", ""CiudadId"") DO NOTHING;

                UPDATE ""Citas""
                SET ""CiudadId"" = (SELECT ""Id"" FROM ""Ciudades"" WHERE ""CodigoDane"" = '11001' LIMIT 1)
                WHERE ""CiudadId"" IS NULL;

                UPDATE ""Operadores""
                SET ""CiudadId"" = (SELECT ""Id"" FROM ""Ciudades"" WHERE ""CodigoDane"" = '11001' LIMIT 1)
                WHERE ""CiudadId"" IS NULL;

                COMMENT ON TABLE ""Paises"" IS 'Catálogo maestro de países con código ISO2 único y divisa base (OCP).';
                COMMENT ON TABLE ""Departamentos"" IS 'Catálogo de departamentos/estados con código DIVIPOLA (DANE) único por país.';
                COMMENT ON TABLE ""Ciudades"" IS 'Catálogo de ciudades/municipios con cobertura operativa; MVP sembrado solo con Bogotá D.C. (11001).';
                COMMENT ON TABLE ""TarifasActividadCiudad"" IS 'Tarifario dinámico por actividad y ciudad; evita recargos quemados en código fuente.';
                COMMENT ON COLUMN ""TarifasActividadCiudad"".""RecargosJson"" IS 'Arreglo JSONB de recargos aplicables (movilidad, insumos, etc.) sumados 100% en servidor.';
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Citas_Ciudades_CiudadId",
                table: "Citas");

            migrationBuilder.DropForeignKey(
                name: "FK_Operadores_Ciudades_CiudadId",
                table: "Operadores");

            migrationBuilder.DropTable(
                name: "TarifasActividadCiudad");

            migrationBuilder.DropTable(
                name: "Ciudades");

            migrationBuilder.DropTable(
                name: "Departamentos");

            migrationBuilder.DropTable(
                name: "Paises");

            migrationBuilder.DropIndex(
                name: "IX_Usuarios_Email",
                table: "Usuarios");

            migrationBuilder.DropIndex(
                name: "IX_Operadores_CiudadId",
                table: "Operadores");

            migrationBuilder.DropIndex(
                name: "IX_Citas_CiudadId",
                table: "Citas");

            migrationBuilder.DropColumn(
                name: "CiudadId",
                table: "Operadores");

            migrationBuilder.DropColumn(
                name: "CiudadId",
                table: "Citas");
        }
    }
}
