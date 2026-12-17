using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace API.Migrations
{
    /// <inheritdoc />
    public partial class Fase2CParametrosSistemaEImagenesMedios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ImagenUrl",
                table: "MediosTransporte",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImagenUrl",
                table: "MediosPago",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ParametrosSistema",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Clave = table.Column<string>(type: "text", nullable: false),
                    Valor = table.Column<string>(type: "text", nullable: false),
                    TipoDato = table.Column<string>(type: "text", nullable: false),
                    EsPublico = table.Column<bool>(type: "boolean", nullable: false),
                    Descripcion = table.Column<string>(type: "text", nullable: false),
                    Activo = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParametrosSistema", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ParametrosSistema_Clave",
                table: "ParametrosSistema",
                column: "Clave",
                unique: true);

            // Propósito: Sembrar parámetros operativos y de UI en PostgreSQL y documentar columnas ImagenUrl (Cero Hardcode)
        // Impacto OCP / Seguridad: Permite modificar reglas operativas, listas y logos de pago sin recompilar
        migrationBuilder.Sql(@"
            INSERT INTO ""ParametrosSistema"" (""Clave"", ""Valor"", ""TipoDato"", ""EsPublico"", ""Descripcion"", ""Activo"")
            VALUES
                ('HORAS_ANTICIPACION_MINIMA', '1', 'ENTERO', true, 'Horas mínimas de anticipación para programar una cita.', true),
                ('MAXIMO_DIAS_RECURRENCIA', '14', 'ENTERO', true, 'Máximo de días calendario entre la primera y última sesión recurrente.', true),
                ('MAXIMO_DIAS_PROGRAMACION', '30', 'ENTERO', true, 'Horizonte máximo en días hacia el futuro permitido para agendar.', true),
                ('MAXIMO_LONGITUD_TEXTO_CAMPO', '1000', 'ENTERO', false, 'Longitud máxima de caracteres permitida en respuestas de formularios dinámicos.', true),
                ('VENTANA_CONFIRMACION_MINUTOS', '5', 'ENTERO', true, 'Minutos máximos para confirmar llegada del operador antes de cancelar con penalización.', true),
                ('PORCENTAJE_PENALIZACION_CANCELACION', '10', 'ENTERO', true, 'Porcentaje retenido por no confirmación dentro de la ventana de llegada.', true),
                ('TIPOS_EDIFICIO', '[""Residencia"",""Apartamento"",""Oficina"",""Local comercial""]', 'JSON', true, 'Opciones de tipo de inmueble mostradas al cliente al registrar dirección.', true),
                ('ETIQUETAS_UBICACION', '[""Casa"",""Oficina"",""Otro""]', 'JSON', true, 'Etiquetas de ubicación frecuente para direcciones del cliente.', true)
            ON CONFLICT (""Clave"") DO NOTHING;

            COMMENT ON TABLE ""ParametrosSistema"" IS 'Parámetros operativos y listas de UI gobernados desde PostgreSQL bajo principio OCP (Cero Hardcode).';
            COMMENT ON COLUMN ""ParametrosSistema"".""EsPublico"" IS 'Controla si el parámetro se expone en GET /api/Catalogos/parametros-publicos hacia Flutter.';
            COMMENT ON COLUMN ""MediosPago"".""ImagenUrl"" IS 'URL del logo oficial del medio de pago desde AppServiciosGenerales-Images; reemplaza switches de íconos en código.';
            COMMENT ON COLUMN ""MediosTransporte"".""ImagenUrl"" IS 'URL del ícono oficial del medio de transporte desde AppServiciosGenerales-Images.';
     ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ParametrosSistema");

            migrationBuilder.DropColumn(
                name: "ImagenUrl",
                table: "MediosTransporte");

            migrationBuilder.DropColumn(
                name: "ImagenUrl",
                table: "MediosPago");
        }
    }
}
