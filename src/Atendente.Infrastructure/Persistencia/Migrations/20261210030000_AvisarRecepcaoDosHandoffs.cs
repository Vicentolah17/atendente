using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atendente.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AvisarRecepcaoDosHandoffs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "aviso_a_recepcao",
                table: "handoffs",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "proximo_aviso_a_recepcao_em",
                table: "handoffs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "recepcao_avisada_em",
                table: "handoffs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "tentativas_de_aviso_a_recepcao",
                table: "handoffs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ultimo_erro_do_aviso_a_recepcao",
                table: "handoffs",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "wamid_do_aviso_a_recepcao",
                table: "handoffs",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "phone_number_id",
                table: "conversas",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "telefone_recepcao",
                table: "clinicas",
                type: "character varying(15)",
                maxLength: 15,
                nullable: true);

            // Handoffs de antes do aviso existir não são avisados agora, fora de hora: ficam registrados como não enviados.
            migrationBuilder.Sql(
                """
                UPDATE handoffs
                SET aviso_a_recepcao = 'Falhou',
                    ultimo_erro_do_aviso_a_recepcao = 'Handoff criado antes do aviso à recepção existir.'
                WHERE aviso_a_recepcao = '';
                """);

            migrationBuilder.CreateIndex(
                name: "ix_handoffs_aviso_a_recepcao_pendente",
                table: "handoffs",
                column: "proximo_aviso_a_recepcao_em",
                filter: "aviso_a_recepcao = 'Pendente'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_handoffs_aviso_a_recepcao_pendente",
                table: "handoffs");

            migrationBuilder.DropColumn(
                name: "aviso_a_recepcao",
                table: "handoffs");

            migrationBuilder.DropColumn(
                name: "proximo_aviso_a_recepcao_em",
                table: "handoffs");

            migrationBuilder.DropColumn(
                name: "recepcao_avisada_em",
                table: "handoffs");

            migrationBuilder.DropColumn(
                name: "tentativas_de_aviso_a_recepcao",
                table: "handoffs");

            migrationBuilder.DropColumn(
                name: "ultimo_erro_do_aviso_a_recepcao",
                table: "handoffs");

            migrationBuilder.DropColumn(
                name: "wamid_do_aviso_a_recepcao",
                table: "handoffs");

            migrationBuilder.DropColumn(
                name: "phone_number_id",
                table: "conversas");

            migrationBuilder.DropColumn(
                name: "telefone_recepcao",
                table: "clinicas");
        }
    }
}
