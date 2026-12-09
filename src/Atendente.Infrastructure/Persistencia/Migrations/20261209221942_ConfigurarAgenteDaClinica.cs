using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atendente.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class ConfigurarAgenteDaClinica : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "agente_link_aviso_privacidade",
                table: "clinicas",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "agente_max_tokens",
                table: "clinicas",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "agente_modelo",
                table: "clinicas",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "agente_nome",
                table: "clinicas",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "agente_regras_extras",
                table: "clinicas",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "agente_tom",
                table: "clinicas",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "agente_link_aviso_privacidade",
                table: "clinicas");

            migrationBuilder.DropColumn(
                name: "agente_max_tokens",
                table: "clinicas");

            migrationBuilder.DropColumn(
                name: "agente_modelo",
                table: "clinicas");

            migrationBuilder.DropColumn(
                name: "agente_nome",
                table: "clinicas");

            migrationBuilder.DropColumn(
                name: "agente_regras_extras",
                table: "clinicas");

            migrationBuilder.DropColumn(
                name: "agente_tom",
                table: "clinicas");
        }
    }
}
