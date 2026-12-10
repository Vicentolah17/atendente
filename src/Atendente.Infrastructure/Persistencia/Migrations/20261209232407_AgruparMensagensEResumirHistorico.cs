using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atendente.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AgruparMensagensEResumirHistorico : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_mensagens_entrada_clinica_id",
                table: "mensagens_entrada");

            migrationBuilder.AddColumn<string>(
                name: "remetente",
                table: "mensagens_entrada",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            // Mensagens que já estavam na fila: o remetente sai do payload guardado (messages[0].from).
            // Sem isso, todas ficariam com remetente vazio e seriam agrupadas como um paciente só.
            migrationBuilder.Sql(
                """
                UPDATE mensagens_entrada
                SET remetente = COALESCE(payload_bruto -> 'messages' -> 0 ->> 'from', '')
                WHERE remetente = '';
                """);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "resumo_ate",
                table: "conversas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_mensagens_entrada_clinica_id_remetente_status",
                table: "mensagens_entrada",
                columns: new[] { "clinica_id", "remetente", "status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_mensagens_entrada_clinica_id_remetente_status",
                table: "mensagens_entrada");

            migrationBuilder.DropColumn(
                name: "remetente",
                table: "mensagens_entrada");

            migrationBuilder.DropColumn(
                name: "resumo_ate",
                table: "conversas");

            migrationBuilder.CreateIndex(
                name: "ix_mensagens_entrada_clinica_id",
                table: "mensagens_entrada",
                column: "clinica_id");
        }
    }
}
