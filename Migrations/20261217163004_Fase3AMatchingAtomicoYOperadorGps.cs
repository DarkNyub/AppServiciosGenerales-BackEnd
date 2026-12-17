using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace API.Migrations
{
    /// <inheritdoc />
    public partial class Fase3AMatchingAtomicoYOperadorGps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "LatitudActual",
                table: "Operadores",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "LongitudActual",
                table: "Operadores",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RadioCoberturaKm",
                table: "Operadores",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "UltimaUbicacionUtc",
                table: "Operadores",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PermiteEquipoPesado",
                table: "MediosTransporte",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Propósito: Sembrar parámetros de radio GPS en ParametrosSistema, inicializar operadores existentes y documentar esquema Fase 3A
            // Impacto OCP / Seguridad: Evita radios y compatibilidad de equipos hardcodeados; habilita matching geográfico atómico
            migrationBuilder.Sql(@"
                INSERT INTO ""ParametrosSistema"" (""Clave"", ""Valor"", ""TipoDato"", ""EsPublico"", ""Descripcion"", ""Activo"")
                VALUES
                    ('RADIO_COBERTURA_MIN_KM', '1', 'ENTERO', true, 'Radio mínimo en kilómetros configurable por el operador.', true),
                    ('RADIO_COBERTURA_DEFAULT_KM', '10', 'ENTERO', true, 'Radio de cobertura inicial en kilómetros asignado al registrar un operador.', true),
                    ('RADIO_COBERTURA_MAX_KM', '50', 'ENTERO', true, 'Radio máximo en kilómetros configurable por el operador.', true)
                ON CONFLICT (""Clave"") DO NOTHING;

                UPDATE ""Operadores""
                SET ""RadioCoberturaKm"" = 10
                WHERE ""RadioCoberturaKm"" <= 0;

                COMMENT ON COLUMN ""Operadores"".""LatitudActual"" IS 'Última latitud GPS reportada por el prestador para filtrado de ofertas por radio.';
                COMMENT ON COLUMN ""Operadores"".""LongitudActual"" IS 'Última longitud GPS reportada por el prestador para filtrado de ofertas por radio.';
                COMMENT ON COLUMN ""Operadores"".""RadioCoberturaKm"" IS 'Radio dinámico de cobertura en km gobernado por ParametrosSistema (MIN/DEFAULT/MAX).';
                COMMENT ON COLUMN ""Operadores"".""UltimaUbicacionUtc"" IS 'Timestamp UTC del servidor de la última actualización GPS del prestador.';
                COMMENT ON COLUMN ""MediosTransporte"".""PermiteEquipoPesado"" IS 'Define por BD si este medio de transporte puede atender actividades con RequiereEquipo = true (OCP).';
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LatitudActual",
                table: "Operadores");

            migrationBuilder.DropColumn(
                name: "LongitudActual",
                table: "Operadores");

            migrationBuilder.DropColumn(
                name: "RadioCoberturaKm",
                table: "Operadores");

            migrationBuilder.DropColumn(
                name: "UltimaUbicacionUtc",
                table: "Operadores");

            migrationBuilder.DropColumn(
                name: "PermiteEquipoPesado",
                table: "MediosTransporte");
        }
    }
}
